using System.Collections.Concurrent;
using BarRaider.SdTools;
using SumatraStreamDeckController.State;

namespace SumatraStreamDeckController.Dde;

/// <summary>
/// Talks to a running SumatraPDF over DDE: sends commands such as <c>[CmdGoToNextPage]</c>, and requests such as
/// <c>[GetFileState]</c> (SumatraPDF 3.7+).
/// <para>
/// DDEML handles belong to the thread that created them, so one dedicated thread runs every transaction, in order. It
/// keeps the conversation open between transactions, and reconnects when SumatraPDF has been closed or restarted.
/// </para>
/// <para>
/// Connecting can block: <c>DdeConnect</c> waits for every top-level window and has no timeout, so a hung window
/// anywhere on the desktop can hold it up. Every transaction therefore has a deadline. Callers get their answer by then
/// even if the DDE thread is stuck, and a transaction that hasn't been sent by then is dropped, so queued key presses
/// don't all turn pages at once when the thread recovers.
/// </para>
/// <para>
/// A command that has already been sent can't be called back, so it may still run after its key has shown the alert.
/// </para>
/// </summary>
public sealed class SumatraDdeClient : ISumatraClient, IDisposable
{
    private static readonly Lazy<SumatraDdeClient> _instance = new(() => new());

    public static SumatraDdeClient Instance => _instance.Value;

    public static void DisposeInstance()
    {
        if (_instance.IsValueCreated)
        {
            _instance.Value.Dispose();
        }
    }

    private const uint ExecuteTimeoutMs = 2000;

    /// <summary>
    /// Requests are made several times a second for the displays, and a SumatraPDF that doesn't support them (before
    /// 3.7) doesn't answer at all, so they give up much sooner than commands.
    /// </summary>
    private const uint RequestTimeoutMs = 500;

    /// <summary>
    /// The longest a caller waits for a transaction, including its time in the queue. This is long enough to wait behind
    /// a command that opens a dialog (<see cref="ExecuteTimeoutMs"/>) and then reconnect once, so it is only reached when
    /// the DDE thread is stuck, e.g. in <c>DdeConnect</c>.
    /// </summary>
    private static readonly TimeSpan _deadline = TimeSpan.FromSeconds(5);

    /// <summary>How long <see cref="Dispose"/> waits for the DDE thread, so a stuck one can't keep the plugin from closing.</summary>
    private static readonly TimeSpan _disposeTimeout = TimeSpan.FromSeconds(2);

    private readonly BlockingCollection<WorkItem> _queue = [];
    private readonly IDdeTransport _dde;
    private readonly ISumatraWindows _windows;
    private readonly TimeProvider _time;
    private readonly Thread _thread;
    private IntPtr _conversation;
    private IntPtr _connectedWindow;

    private SumatraDdeClient()
        : this(new DdemlTransport(), DesktopSumatraWindows.Instance, TimeProvider.System)
    {
    }

    internal SumatraDdeClient(IDdeTransport dde, ISumatraWindows windows, TimeProvider time)
    {
        _dde = dde;
        _windows = windows;
        _time = time;
        _thread = new(Run) { IsBackground = true, Name = "SumatraPDF DDE" };
        _thread.Start();
    }

    /// <inheritdoc/>
    /// <remarks>
    /// Raised off the DDE thread, so a slow handler doesn't hold up the next transaction; also for a command accepted
    /// after its caller stopped waiting (see the class comment).
    /// </remarks>
    public event Action? CommandExecuted;

    /// <inheritdoc/>
    /// <remarks>
    /// Set each time a conversation is opened, from <c>DdeQueryConvInfo</c>'s partner window, or to zero if that is
    /// unknown. It is kept after the conversation closes, so <see cref="SumatraStateReader"/> can tell which window
    /// didn't answer a request.
    /// </remarks>
    public IntPtr ConnectedWindow => Volatile.Read(ref _connectedWindow);

    /// <inheritdoc/>
    public async Task<bool> ExecuteAsync(string command) => await Enqueue(command, isRequest: false) is not null;

    /// <inheritdoc/>
    public Task<string?> RequestAsync(string item) => Enqueue(item, isRequest: true);

    /// <summary>
    /// Finishes what is queued, closes the conversation and ends the DDE thread. Stops waiting for that after
    /// <see cref="_disposeTimeout"/>.
    /// </summary>
    public void Dispose()
    {
        _queue.CompleteAdding();
        _thread.Join(_disposeTimeout);
    }

    private Task<string?> Enqueue(string text, bool isRequest)
    {
        var done = new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);

        try
        {
            _queue.Add(new(text, isRequest, done));
        }
        catch (InvalidOperationException)
        {
            done.TrySetResult(null);
            return done.Task;
        }

        // Completes the task with null if the DDE thread hasn't answered in time; the DDE thread then gives the item up
        // at its next step (see Transact).
        var deadline = new CancellationTokenSource(_deadline, _time);
        deadline.Token.Register(() => done.TrySetResult(null));
        done.Task.ContinueWith(_ => deadline.Dispose(), CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);

        return done.Task;
    }

    private void Run()
    {
        var error = _dde.Initialize();

        if (error != 0)
        {
            LogHelper.Log(TracingLevel.ERROR, $"DdeInitialize failed: 0x{error:X}");

            foreach (var item in _queue.GetConsumingEnumerable())
            {
                item.Done.TrySetResult(null);
            }

            return;
        }

        try
        {
            foreach (var item in _queue.GetConsumingEnumerable())
            {
                Process(item);
            }
        }
        finally
        {
            Disconnect();
            _dde.Uninitialize();
        }
    }

    private void Process(WorkItem item)
    {
        string? result;

        try
        {
            result = Transact(item);
        }
        catch (Exception ex)
        {
            LogHelper.Log(TracingLevel.ERROR, $"DDE {item.Text} failed: {ex}");
            result = null;
        }

        var answered = item.Done.TrySetResult(result);

        if (result is null || item.IsRequest)
        {
            return;
        }

        if (!answered)
        {
            LogHelper.Log(TracingLevel.WARN, $"{item.Text} was accepted after its key had already shown the alert");
        }

        // It did run, so the displays should show what it did, whether or not the caller still waited.
        NotifyCommandExecuted();
    }

    /// <summary>Runs one transaction: returns the reply for a request, "" for an accepted command, null on failure.</summary>
    private string? Transact(WorkItem item)
    {
        // A held conversation goes stale when SumatraPDF closes or restarts, and the transaction then fails without
        // reaching it. Reconnect once and retry in that case only: after a timeout SumatraPDF may still run a command,
        // and a rejected one would just be rejected again.
        for (var attempt = 0; attempt < 2; attempt++)
        {
            // Checked again after connecting, which can take long (see the class comment).
            if (GaveUp(item) || (_conversation == IntPtr.Zero && (!Connect(item) || GaveUp(item))))
            {
                return null;
            }

            string? result;
            uint error;

            if (item.IsRequest)
            {
                (result, error) = _dde.Request(_conversation, item.Text, RequestTimeoutMs);
            }
            else
            {
                error = _dde.Execute(_conversation, item.Text, ExecuteTimeoutMs);
                result = error == 0 ? "" : null;
            }

            if (result is not null)
            {
                return result;
            }

            if (error is DdeError.ExecAckTimeout or DdeError.DataAckTimeout or DdeError.NotProcessed)
            {
                if (item.IsRequest)
                {
                    // This is most likely a SumatraPDF before 3.7, which doesn't answer requests. The conversation is unusable
                    // afterwards (the next command times out, later ones fail), so close it and let the next transaction open
                    // a new one. SumatraStateReader logs what this means, once per window.
                    LogHelper.Log(TracingLevel.DEBUG, $"{item.Text} unanswered (0x{error:X}); reconnecting for the next transaction");
                    Disconnect();
                }
                else
                {
                    LogHelper.Log(TracingLevel.WARN, $"{item.Text} failed: 0x{error:X}");
                }

                return null;
            }

            // Usually SumatraPDF was closed or restarted since the conversation was opened.
            LogHelper.Log(LevelFor(item), $"{item.Text} failed (0x{error:X}); reconnecting");
            Disconnect();
        }

        return null;
    }

    /// <summary>
    /// Whether <paramref name="item"/>'s caller has stopped waiting for it (its deadline has passed), so it must not be
    /// sent any more: a command run now would come as a surprise after its key showed the alert.
    /// </summary>
    private static bool GaveUp(WorkItem item)
    {
        if (!item.Done.Task.IsCompleted)
        {
            return false;
        }

        LogHelper.Log(item.IsRequest ? TracingLevel.DEBUG : TracingLevel.WARN, $"{item.Text} dropped: not sent within {_deadline.TotalSeconds:0} s");
        return true;
    }

    private bool Connect(WorkItem item)
    {
        // DdeConnect broadcasts to every top-level window and can't be given a time limit, so it isn't tried when there is nothing to connect to.
        // The poll checks for a window itself, but a key press or a dial turn while SumatraPDF is closed comes straight here, and so fails at once.
        if (_windows.FindWindow() == IntPtr.Zero)
        {
            LogHelper.Log(LevelFor(item), $"{item.Text}: SumatraPDF isn't running");
            return false;
        }

        if (!_windows.AnyResponsiveWindow())
        {
            LogHelper.Log(LevelFor(item), $"{item.Text}: SumatraPDF isn't responding; not connecting");
            return false;
        }

        _conversation = _dde.Connect();

        if (_conversation == IntPtr.Zero)
        {
            LogHelper.Log(LevelFor(item), $"{item.Text}: DdeConnect failed (0x{_dde.LastError():X})");
            return false;
        }

        // If the window is unknown, store zero rather than keep the previous conversation's window. The state reader then
        // falls back to the topmost window, instead of one the commands may no longer go to.
        Volatile.Write(ref _connectedWindow, PartnerWindow());
        return true;
    }

    /// <summary>
    /// The SumatraPDF frame window at the other end of the conversation, or zero if it can't be told. SumatraPDF
    /// doesn't use DDEML: its frame window procedure answers WM_DDE_INITIATE itself, so the partner window is the frame
    /// (checked with 3.5.2 and 3.7, also with several windows in one process; commands then go to that window,
    /// whichever one is in front).
    /// </summary>
    private IntPtr PartnerWindow()
    {
        var partner = _dde.PartnerWindow(_conversation);
        return partner == IntPtr.Zero ? IntPtr.Zero : _windows.FrameOf(partner);
    }

    private void Disconnect()
    {
        if (_conversation == IntPtr.Zero)
        {
            return;
        }

        _dde.Disconnect(_conversation);
        _conversation = IntPtr.Zero;
    }

    /// <summary>
    /// The log level for something expected that went wrong, such as SumatraPDF not running: INFO for a command (the
    /// user pressed something and got the alert), DEBUG for a request, which the poll makes twice a second.
    /// </summary>
    private static TracingLevel LevelFor(WorkItem item) => item.IsRequest ? TracingLevel.DEBUG : TracingLevel.INFO;

    private void NotifyCommandExecuted()
    {
        var handlers = CommandExecuted;
        if (handlers is null)
        {
            return;
        }

        // Off the DDE thread: a handler that reads SumatraPDF's window (before 3.7) sends it messages, which would hold
        // up the next command.
        ThreadPool.QueueUserWorkItem(_ =>
        {
            try
            {
                handlers();
            }
            catch (Exception ex)
            {
                LogHelper.Log(TracingLevel.ERROR, $"CommandExecuted handler failed: {ex}");
            }
        });
    }

    private sealed record WorkItem(string Text, bool IsRequest, TaskCompletionSource<string?> Done);
}

using System.Collections.Concurrent;
using BarRaider.SdTools;

namespace SumatraStreamDeckController;

/// <summary>
/// Talks to a running SumatraPDF over DDE (service <c>SUMATRA</c>, topic <c>control</c>): execute transactions run
/// commands such as <c>[CmdGoToNextPage]</c>, and request transactions (SumatraPDF 3.7+) ask for information such as
/// <c>[GetFileState]</c>.
/// <para>
/// DDEML instance and conversation handles belong to the thread that created them, so one dedicated thread owns
/// them and runs every transaction, in the order they were queued. The conversation is kept open between transactions
/// so a key press does not have to broadcast a new connection request to every top-level window, and is re-opened when
/// SumatraPDF has been closed or restarted in the meantime.
/// </para>
/// <para>
/// Connecting is the one step that can't be given a time limit: <c>DdeConnect</c> sends WM_DDE_INITIATE to every
/// top-level window, waits for their answers, and has no timeout parameter. How it treats a window that doesn't take
/// its messages isn't documented. Wine's DDEML, for one, broadcasts with <c>SendMessageTimeout(SMTO_ABORTIFHUNG)</c>,
/// which skips windows Windows already considers hung (no messages taken for 5 seconds) but still waits for one that
/// has only just stopped responding; if Windows' own DDEML does the same or less, a hung or busy window anywhere on
/// the desktop can hold up the connect. Nothing here can make it return sooner, so the client limits the damage:
/// </para>
/// <list type="bullet">
/// <item>It connects only when it has to: the conversation is kept open, and no connect is tried while no SumatraPDF
/// window is open, or while every SumatraPDF window is hung. That last check is only a cheap way to skip a connect that
/// can't succeed, not a protection against stalls: Windows reports a window as hung only after it hasn't taken its
/// messages for about 5 seconds, the check passes as soon as one SumatraPDF window responds, and it says nothing
/// about the other programs on the desktop.</item>
/// <item>Every queued transaction has a deadline. The caller gets its answer (false, or null) by then even while the
/// DDE thread is stuck. A transaction whose deadline has passed is given up without being sent: before it starts,
/// after a slow connect, and before the retry on a new conversation. So key presses made while the thread was stuck
/// don't all turn pages at once when it recovers.</item>
/// </list>
/// <para>
/// A command that has been sent can't be called back, so it may still run after its key has shown the alert:
/// </para>
/// <list type="bullet">
/// <item>Sent before its deadline passed (it was queued behind others) and accepted afterwards, at most
/// <see cref="ExecuteTimeoutMs"/> after it was sent. <see cref="CommandExecuted"/> is raised as for any accepted
/// command, so the displays show what it did.</item>
/// <item>Not acknowledged within <see cref="ExecuteTimeoutMs"/> (SumatraPDF is busy, e.g. loading a large file, or
/// shows a dialog). The key shows the alert then, but the command is already in SumatraPDF's queue and runs whenever
/// SumatraPDF gets to it, with no time limit. <see cref="CommandExecuted"/> isn't raised, so the displays catch up on
/// the next poll.</item>
/// </list>
/// <para>
/// A connect that blocks for good (a window that never answers and that Windows doesn't skip) leaves the DDE thread
/// stuck until that window is gone. Until then every key shows the alert and the displays fall back to reading
/// SumatraPDF's window.
/// </para>
/// </summary>
public sealed class SumatraDdeClient : ISumatraClient, IDisposable
{
    /// <summary>
    /// Created on first use, not when the type is first touched: creating it starts the DDE thread, which tests (and
    /// anything else that only uses the type's other members) must not do.
    /// </summary>
    private static readonly Lazy<SumatraDdeClient> _instance = new(() => new());

    public static SumatraDdeClient Instance => _instance.Value;

    /// <summary>Disposes the shared client at shutdown, without creating it (and starting DDE) just to dispose it.</summary>
    public static void DisposeShared()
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
    /// How long a caller waits at most for a transaction, queueing included. Longer than one that waits behind a
    /// command that opens a dialog (<see cref="ExecuteTimeoutMs"/>) and then reconnects once, so it is only reached
    /// when the DDE thread is stuck, e.g. in <c>DdeConnect</c>.
    /// </summary>
    private static readonly TimeSpan _deadline = TimeSpan.FromSeconds(5);

    private readonly BlockingCollection<WorkItem> _queue = [];
    private readonly IDdeTransport _dde;
    private readonly ISumatraWindows _windows;
    private readonly TimeProvider _time;
    private readonly Action<Action> _raiseOffThread;
    private readonly TaskCompletionSource _stopped = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private IntPtr _conversation;
    private IntPtr _connectedWindow;

    private SumatraDdeClient()
        : this(new DdemlTransport(), DesktopSumatraWindows.Instance, TimeProvider.System,
            raise => ThreadPool.QueueUserWorkItem(_ => raise()))
    {
    }

    /// <summary>
    /// For tests: talks over <paramref name="dde"/>, checks <paramref name="windows"/> before connecting, takes the
    /// deadlines from <paramref name="time"/>, and raises <see cref="CommandExecuted"/> through
    /// <paramref name="raiseOffThread"/> (the thread pool, normally).
    /// </summary>
    internal SumatraDdeClient(IDdeTransport dde, ISumatraWindows windows, TimeProvider time, Action<Action> raiseOffThread)
    {
        _dde = dde;
        _windows = windows;
        _time = time;
        _raiseOffThread = raiseOffThread;
        new Thread(Run) { IsBackground = true, Name = "SumatraPDF DDE" }.Start();
    }

    /// <inheritdoc/>
    /// <remarks>
    /// Raised off the DDE thread, so a slow handler doesn't hold up the next transaction; also for a command accepted
    /// after its caller stopped waiting (see the class comment).
    /// </remarks>
    public event Action? CommandExecuted;

    /// <inheritdoc/>
    /// <remarks>
    /// Taken from the conversation (<c>DdeQueryConvInfo</c>'s partner window) each time one is opened, zero if that
    /// can't be told, and kept after it is closed: <see cref="SumatraStateReader"/> uses it after an unanswered request
    /// (which closes the conversation) to tell which window didn't answer.
    /// </remarks>
    public IntPtr ConnectedWindow => Volatile.Read(ref _connectedWindow);

    /// <summary>For tests: completes once the DDE thread has finished, after <see cref="Dispose"/>.</summary>
    internal Task Stopped => _stopped.Task;

    /// <inheritdoc/>
    public async Task<bool> ExecuteAsync(string command) => await Enqueue(command, isRequest: false) is not null;

    /// <inheritdoc/>
    public Task<string?> RequestAsync(string item) => Enqueue(item, isRequest: true);

    /// <summary>Lets the DDE thread finish what is queued (each item gives up at its deadline) and end.</summary>
    public void Dispose() => _queue.CompleteAdding();

    private Task<string?> Enqueue(string text, bool isRequest)
    {
        var done = new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);

        try
        {
            _queue.Add(new(text, isRequest, done));
        }
        catch (InvalidOperationException)
        {
            // Disposed: the plugin is shutting down.
            done.TrySetResult(null);
            return done.Task;
        }

        // Completes the task with null if the DDE thread hasn't answered in time; the DDE thread then gives the item up
        // at its next step (see Transact).
        var deadline = new CancellationTokenSource(_deadline, _time);
        deadline.Token.Register(() => done.TrySetResult(null));
        done.Task.ContinueWith(_ => deadline.Dispose(), CancellationToken.None,
            TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
        return done.Task;
    }

    private void Run()
    {
        try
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
        finally
        {
            _stopped.TrySetResult();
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

        if (result is not null && !item.IsRequest)
        {
            if (!answered)
            {
                // Sent before the deadline, accepted after it (see the class comment).
                LogHelper.Log(TracingLevel.WARN, $"{item.Text} was accepted after its key had already shown the alert");
            }

            // It did run, so the displays should show what it did, whether or not the caller still waited.
            NotifyCommandExecuted();
        }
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
                    // Most likely a SumatraPDF before 3.7, which doesn't answer requests. Its conversation is unusable
                    // afterwards (the next command times out, later ones fail), so start the next one on a new one.
                    // SumatraStateReader logs what this means, once per window.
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

        LogHelper.Log(item.IsRequest ? TracingLevel.DEBUG : TracingLevel.WARN,
            $"{item.Text} dropped: not sent within {_deadline.TotalSeconds:0} s");
        return true;
    }

    private bool Connect(WorkItem item)
    {
        // DdeConnect broadcasts to every top-level window and can't be given a time limit (see the class comment), so
        // it isn't tried when there is nothing to connect to. The poll checks for a window itself, but a key press or
        // a dial turn while SumatraPDF is closed comes straight here, and so fails at once.
        if (_windows.FindWindow() == IntPtr.Zero)
        {
            LogHelper.Log(LevelFor(item), $"{item.Text}: SumatraPDF isn't running");
            return false;
        }

        // Only skips a connect that can't succeed; see the class comment for what it doesn't do.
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

        // Zero if it can't be told, rather than the previous conversation's window, so the state reader falls back to
        // the topmost window instead of showing one the commands may no longer go to.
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
        if (_conversation != IntPtr.Zero)
        {
            _dde.Disconnect(_conversation);
            _conversation = IntPtr.Zero;
        }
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
        _raiseOffThread(() =>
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

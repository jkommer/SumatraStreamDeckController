using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using System.Text;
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
/// </summary>
public sealed class SumatraDdeClient : IDisposable
{
    public static SumatraDdeClient Instance { get; } = new();

    private const string Service = "SUMATRA";
    private const string Topic = "control";
    private const uint ExecuteTimeoutMs = 2000;

    /// <summary>
    /// Requests are made several times a second for the displays, and a SumatraPDF that doesn't support them (before
    /// 3.7) doesn't answer at all, so they give up much sooner than commands.
    /// </summary>
    private const uint RequestTimeoutMs = 500;

    private readonly BlockingCollection<WorkItem> _queue = [];
    private uint _instance;
    private IntPtr _conversation;

    private SumatraDdeClient()
    {
        new Thread(Run) { IsBackground = true, Name = "SumatraPDF DDE" }.Start();
    }

    /// <summary>Raised on the DDE thread after SumatraPDF accepted a command; handlers must return quickly.</summary>
    public event Action? CommandExecuted;

    /// <summary>
    /// Queues <paramref name="command"/> for SumatraPDF. The task completes with true once SumatraPDF has accepted it,
    /// and with false if SumatraPDF is not running, rejected it, or did not answer in time. It never faults.
    /// </summary>
    public async Task<bool> ExecuteAsync(string command) => await Enqueue(command, isRequest: false) is not null;

    /// <summary>
    /// Asks SumatraPDF for <paramref name="item"/>, e.g. <c>[GetFileState]</c>. The task completes with SumatraPDF's
    /// reply, or null if SumatraPDF is not running, doesn't support requests (before 3.7) or did not answer in time.
    /// It never faults.
    /// </summary>
    public Task<string?> RequestAsync(string item) => Enqueue(item, isRequest: true);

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
        }

        return done.Task;
    }

    private void Run()
    {
        var error = Native.DdeInitializeW(ref _instance, Native.Callback, Native.APPCMD_CLIENTONLY, 0);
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

                item.Done.TrySetResult(result);

                if (result is not null && !item.IsRequest)
                {
                    NotifyCommandExecuted();
                }
            }
        }
        finally
        {
            Disconnect();
            Native.DdeUninitialize(_instance);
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
            if (_conversation == IntPtr.Zero && !Connect())
            {
                return null;
            }

            var (result, error) = item.IsRequest ? Request(item.Text) : Execute(item.Text);
            if (result is not null)
            {
                return result;
            }

            if (error is Native.DMLERR_EXECACKTIMEOUT or Native.DMLERR_DATAACKTIMEOUT or Native.DMLERR_NOTPROCESSED)
            {
                if (item.IsRequest)
                {
                    // Most likely a SumatraPDF before 3.7, which doesn't answer requests. Its conversation is unusable
                    // afterwards (the next command times out, later ones fail), so start the next one on a new one.
                    LogHelper.Log(TracingLevel.INFO, $"{item.Text} unanswered (0x{error:X}); reconnecting for the next transaction");
                    Disconnect();
                }
                else
                {
                    LogHelper.Log(TracingLevel.WARN, $"{item.Text} failed: 0x{error:X}");
                }

                return null;
            }

            LogHelper.Log(TracingLevel.INFO, $"{item.Text} failed (0x{error:X}); reconnecting");
            Disconnect();
        }

        return null;
    }

    private bool Connect()
    {
        var service = Native.DdeCreateStringHandleW(_instance, Service, Native.CP_WINUNICODE);
        var topic = Native.DdeCreateStringHandleW(_instance, Topic, Native.CP_WINUNICODE);
        try
        {
            _conversation = Native.DdeConnect(_instance, service, topic, IntPtr.Zero);
        }
        finally
        {
            Native.DdeFreeStringHandle(_instance, service);
            Native.DdeFreeStringHandle(_instance, topic);
        }

        return _conversation != IntPtr.Zero;
    }

    private (string? Result, uint Error) Execute(string command)
    {
        var data = Encoding.Unicode.GetBytes(command + "\0");
        var result = Native.DdeClientTransaction(data, (uint)data.Length, _conversation, IntPtr.Zero, 0,
            Native.XTYP_EXECUTE, ExecuteTimeoutMs, out _);

        return result != IntPtr.Zero ? ("", 0) : (null, Native.DdeGetLastError(_instance));
    }

    private (string? Result, uint Error) Request(string item)
    {
        var itemHandle = Native.DdeCreateStringHandleW(_instance, item, Native.CP_WINUNICODE);
        IntPtr data;
        try
        {
            data = Native.DdeClientTransaction(null, 0, _conversation, itemHandle, Native.CF_UNICODETEXT,
                Native.XTYP_REQUEST, RequestTimeoutMs, out _);
        }
        finally
        {
            Native.DdeFreeStringHandle(_instance, itemHandle);
        }

        if (data == IntPtr.Zero)
        {
            return (null, Native.DdeGetLastError(_instance));
        }

        try
        {
            var pointer = Native.DdeAccessData(data, out var size);
            try
            {
                return (Marshal.PtrToStringUni(pointer, (int)(size / 2)).TrimEnd('\0'), 0);
            }
            finally
            {
                Native.DdeUnaccessData(data);
            }
        }
        finally
        {
            Native.DdeFreeDataHandle(data);
        }
    }

    private void Disconnect()
    {
        if (_conversation != IntPtr.Zero)
        {
            Native.DdeDisconnect(_conversation);
            _conversation = IntPtr.Zero;
        }
    }

    private void NotifyCommandExecuted()
    {
        try
        {
            CommandExecuted?.Invoke();
        }
        catch (Exception ex)
        {
            LogHelper.Log(TracingLevel.ERROR, $"CommandExecuted handler failed: {ex}");
        }
    }

    private sealed record WorkItem(string Text, bool IsRequest, TaskCompletionSource<string?> Done);

    private static class Native
    {
        public const uint APPCMD_CLIENTONLY = 0x10;
        public const uint XTYP_EXECUTE = 0x4050;
        public const uint XTYP_REQUEST = 0x20B0;
        public const uint CF_UNICODETEXT = 13;
        public const int CP_WINUNICODE = 1200;
        public const uint DMLERR_DATAACKTIMEOUT = 0x4002;
        public const uint DMLERR_EXECACKTIMEOUT = 0x4005;
        public const uint DMLERR_NOTPROCESSED = 0x4009;

        public delegate IntPtr DdeCallback(uint type, uint format, IntPtr conversation, IntPtr hsz1, IntPtr hsz2,
            IntPtr data, IntPtr data1, IntPtr data2);

        /// <summary>A client-only instance gets no callbacks that need an answer. Static so the GC never collects it while DDEML holds it.</summary>
        public static readonly DdeCallback Callback = (_, _, _, _, _, _, _, _) => IntPtr.Zero;

        [DllImport("user32.dll")]
        public static extern uint DdeInitializeW(ref uint instance, DdeCallback callback, uint flags, uint reserved);

        [DllImport("user32.dll")]
        public static extern bool DdeUninitialize(uint instance);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern IntPtr DdeCreateStringHandleW(uint instance, string value, int codePage);

        [DllImport("user32.dll")]
        public static extern bool DdeFreeStringHandle(uint instance, IntPtr handle);

        [DllImport("user32.dll")]
        public static extern IntPtr DdeConnect(uint instance, IntPtr service, IntPtr topic, IntPtr context);

        [DllImport("user32.dll")]
        public static extern bool DdeDisconnect(IntPtr conversation);

        [DllImport("user32.dll")]
        public static extern IntPtr DdeClientTransaction(byte[]? data, uint length, IntPtr conversation, IntPtr item,
            uint format, uint type, uint timeoutMs, out uint result);

        [DllImport("user32.dll")]
        public static extern IntPtr DdeAccessData(IntPtr data, out uint size);

        [DllImport("user32.dll")]
        public static extern bool DdeUnaccessData(IntPtr data);

        [DllImport("user32.dll")]
        public static extern bool DdeFreeDataHandle(IntPtr data);

        [DllImport("user32.dll")]
        public static extern uint DdeGetLastError(uint instance);
    }
}

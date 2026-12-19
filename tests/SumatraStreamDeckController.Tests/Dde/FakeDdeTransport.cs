using SumatraStreamDeckController.Dde;

namespace SumatraStreamDeckController.Tests.Dde;

/// <summary>
/// An <see cref="IDdeTransport"/> for <see cref="SumatraDdeClient"/> tests: records what the client does, and answers
/// with what the test set up. A test that needs to hold the DDE thread inside a call does so with a <see cref="Gate"/>
/// in one of the <c>On...</c> functions.
/// </summary>
internal sealed class FakeDdeTransport : IDdeTransport
{
    private readonly Lock _lock = new();
    private readonly List<string> _calls = [];
    private readonly HashSet<int> _threads = [];
    private int _nextConversation;

    /// <summary>What <see cref="Initialize"/> returns: 0 for success.</summary>
    public uint InitializeError { get; set; }

    /// <summary>
    /// Runs on each connect before it returns; returns whether it succeeds. By default every connect succeeds at once.
    /// </summary>
    public Func<bool> OnConnect { get; set; } = () => true;

    /// <summary>The partner window of each new conversation.</summary>
    public IntPtr Partner { get; set; }

    /// <summary>Answers each command: 0 for accepted, else a DDEML error. By default every command is accepted.</summary>
    public Func<string, uint> OnExecute { get; set; } = _ => 0;

    /// <summary>Answers each request. By default with "reply".</summary>
    public Func<string, (string? Reply, uint Error)> OnRequest { get; set; } = _ => ("reply", 0);

    /// <summary>Every call the client made, in order: "Initialize", "Connect", "Execute [A]", "Request [B]", "Disconnect", "Uninitialize".</summary>
    public IReadOnlyList<string> Calls
    {
        get
        {
            lock (_lock)
            {
                return [.. _calls];
            }
        }
    }

    /// <summary>The managed thread ids the client called from.</summary>
    public IReadOnlyCollection<int> Threads
    {
        get
        {
            lock (_lock)
            {
                return [.. _threads];
            }
        }
    }

    public uint Initialize()
    {
        Record("Initialize");
        return InitializeError;
    }

    public void Uninitialize() => Record("Uninitialize");

    public IntPtr Connect()
    {
        Record("Connect");
        return OnConnect() ? Interlocked.Increment(ref _nextConversation) : IntPtr.Zero;
    }

    public IntPtr PartnerWindow(IntPtr conversation) => Partner;

    public uint Execute(IntPtr conversation, string command, uint timeoutMs)
    {
        Record($"Execute {command}");
        return OnExecute(command);
    }

    public (string? Reply, uint Error) Request(IntPtr conversation, string item, uint timeoutMs)
    {
        Record($"Request {item}");
        return OnRequest(item);
    }

    public void Disconnect(IntPtr conversation) => Record("Disconnect");

    public uint LastError() => 0x400A;

    private void Record(string call)
    {
        lock (_lock)
        {
            _calls.Add(call);
            _threads.Add(Environment.CurrentManagedThreadId);
        }
    }
}

/// <summary>
/// Holds the DDE thread inside a fake DDE call until the test opens it, so the test can let a deadline pass while
/// the client is busy. <see cref="Wait"/> gives up after a generous time so a broken test can't hang the run.
/// </summary>
internal sealed class Gate
{
    private readonly TaskCompletionSource _entered = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly ManualResetEventSlim _open = new();

    /// <summary>Completes when the DDE thread has reached <see cref="Wait"/>.</summary>
    public Task Entered => _entered.Task;

    /// <summary>Called on the DDE thread: blocks until <see cref="Open"/>.</summary>
    public void Wait()
    {
        _entered.TrySetResult();
        _open.Wait(TimeSpan.FromSeconds(30));
    }

    public void Open() => _open.Set();
}

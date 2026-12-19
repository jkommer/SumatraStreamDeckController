using SumatraStreamDeckController.Dde;

namespace SumatraStreamDeckController.Tests.Dde;

/// <summary>
/// An <see cref="ISumatraClient"/> for tests: records the commands sent. By default every command is accepted at once,
/// so an action's whole reaction to an event has happened by the time the event method returns. With
/// <see cref="HoldCommands"/> set, commands stay in flight until the test completes them.
/// </summary>
internal sealed class FakeSumatraClient : ISumatraClient
{
    private readonly Queue<TaskCompletionSource<bool>> _inFlight = [];

    /// <summary>Every command sent, in order.</summary>
    public List<string> Executed { get; } = [];

    /// <summary>What a command returns when it isn't held: true for accepted.</summary>
    public bool Accept { get; set; } = true;

    /// <summary>When true, commands stay in flight until <see cref="Complete"/> is called.</summary>
    public bool HoldCommands { get; set; }

    /// <summary>The number of commands in flight.</summary>
    public int InFlight => _inFlight.Count;

    /// <summary>The reply to every request; null for none (SumatraPDF before 3.7, or not running).</summary>
    public string? Reply { get; set; }

    /// <summary>How many requests were made.</summary>
    public int Requests { get; private set; }

    /// <summary>Called on each request before it is answered, e.g. to change <see cref="ConnectedWindow"/> as a new conversation would.</summary>
    public Action? OnRequest { get; set; }

    public IntPtr ConnectedWindow { get; set; }

    public event Action? CommandExecuted;

    public Task<bool> ExecuteAsync(string command)
    {
        Executed.Add(command);

        if (!HoldCommands)
        {
            return Task.FromResult(Accept);
        }

        // Not RunContinuationsAsynchronously: completing it runs the caller's continuation at once, so the test
        // sees the caller's reaction as soon as Complete returns.
        var done = new TaskCompletionSource<bool>();
        _inFlight.Enqueue(done);

        return done.Task;
    }

    public Task<string?> RequestAsync(string item)
    {
        Requests++;
        OnRequest?.Invoke();
        return Task.FromResult(Reply);
    }

    /// <summary>Completes the oldest command in flight with <paramref name="accepted"/>.</summary>
    public void Complete(bool accepted = true) => _inFlight.Dequeue().SetResult(accepted);

    public void RaiseCommandExecuted() => CommandExecuted?.Invoke();
}

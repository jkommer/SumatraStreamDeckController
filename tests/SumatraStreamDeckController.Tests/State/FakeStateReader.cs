using SumatraStreamDeckController.State;

namespace SumatraStreamDeckController.Tests.State;

/// <summary>
/// An <see cref="ISumatraStateReader"/> for poller tests. By default a read returns <see cref="State"/> at once; with
/// <see cref="HoldReads"/> set, reads stay running until the test completes them.
/// </summary>
internal sealed class FakeStateReader : ISumatraStateReader
{
    private readonly Queue<TaskCompletionSource<SumatraState>> _running = [];

    /// <summary>What a read returns when it isn't held.</summary>
    public SumatraState State { get; set; } = SumatraState.None;

    /// <summary>When true, reads stay running until <see cref="Complete"/> is called.</summary>
    public bool HoldReads { get; set; }

    /// <summary>How many reads were started.</summary>
    public int Reads { get; private set; }

    /// <summary>The number of reads still running.</summary>
    public int Running => _running.Count;

    public Task<SumatraState> ReadAsync()
    {
        Reads++;

        if (!HoldReads)
        {
            return Task.FromResult(State);
        }

        // Not RunContinuationsAsynchronously: completing it runs the poller's continuation at once.
        var done = new TaskCompletionSource<SumatraState>();
        _running.Enqueue(done);

        return done.Task;
    }

    /// <summary>Completes the oldest running read with <paramref name="state"/>.</summary>
    public void Complete(SumatraState state) => _running.Dequeue().SetResult(state);
}

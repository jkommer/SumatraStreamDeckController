using SumatraStreamDeckController.State;

namespace SumatraStreamDeckController.Tests.State;

/// <summary>An <see cref="ISumatraStateSource"/> for action tests: the test hands the subscribers each state.</summary>
internal sealed class FakeStateSource : ISumatraStateSource
{
    private readonly List<Func<SumatraState, Task<bool>>> _subscribers = [];

    public int Subscribers => _subscribers.Count;

    public IDisposable Subscribe(Func<SumatraState, Task<bool>> handler)
    {
        _subscribers.Add(handler);
        return new Release(() => _subscribers.Remove(handler));
    }

    /// <summary>Hands <paramref name="state"/> to every subscriber; returns whether each of them showed it.</summary>
    public async Task<bool[]> RaiseAsync(SumatraState state) => await Task.WhenAll(_subscribers.ToArray().Select(show => show(state)));

    private sealed class Release(Action release) : IDisposable
    {
        public void Dispose() => release();
    }
}

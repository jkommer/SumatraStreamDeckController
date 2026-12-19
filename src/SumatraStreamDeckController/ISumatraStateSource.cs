namespace SumatraStreamDeckController;

/// <summary>Where a key or dial gets SumatraPDF's state from: <see cref="SumatraStatePoller"/>, or a fake in tests.</summary>
public interface ISumatraStateSource
{
    /// <summary>
    /// Calls <paramref name="show"/> with the latest known state now, and again whenever it changes, from a background
    /// thread, until the returned subscription is disposed. <paramref name="show"/> returns false if showing the state
    /// failed (e.g. Stream Deck didn't take the update); the same state is then offered again on the next poll, even
    /// though it hasn't changed. Handlers must not block.
    /// </summary>
    IDisposable Subscribe(Func<SumatraState, Task<bool>> show);
}

/// <summary>Reads SumatraPDF's state once: <see cref="SumatraStateReader"/>, or a fake in tests.</summary>
public interface ISumatraStateReader
{
    /// <summary>Reads the state. Called by one poll at a time.</summary>
    Task<SumatraState> ReadAsync();
}

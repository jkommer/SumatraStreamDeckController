using BarRaider.SdTools;
using SumatraStreamDeckController.State;

namespace SumatraStreamDeckController.Actions;

/// <summary>
/// Tracks what a key or dial is showing (an image state, or the touch strip's values), so an unchanged value isn't
/// sent to Stream Deck again on every state change.
/// <para>
/// If sending fails, <see cref="ShowAsync"/> returns false, which makes the poller offer the state again (see
/// <see cref="ISumatraStateSource.Subscribe"/>). Callers that skipped sending because the same value was already on
/// its way get false too.
/// </para>
/// </summary>
/// <param name="send">Sends a value to Stream Deck.</param>
/// <param name="description">For the log, e.g. "PageDialAction: SetFeedback".</param>
internal sealed class ShownValue<T>(Func<T, Task> send, string description) where T : IEquatable<T>
{
    private readonly Lock _lock = new();
    private T? _value;

    /// <summary>The send of <see cref="_value"/>, running or finished. Null if nothing has been sent or the last send failed.</summary>
    private Task<bool>? _sent;

    /// <summary>1 from the first failed send until one succeeds, otherwise 0.</summary>
    private int _failing;

    /// <summary>Shows <paramref name="value"/> unless it is already shown or being sent. Returns false if sending it failed; never throws.</summary>
    public async Task<bool> ShowAsync(T value)
    {
        Task<bool> sent;
        TaskCompletionSource<bool>? sending = null;
        lock (_lock)
        {
            if (_sent is not null && EqualityComparer<T>.Default.Equals(_value, value))
            {
                sent = _sent;
            }
            else
            {
                sending = new(TaskCreationOptions.RunContinuationsAsynchronously);
                _value = value;
                _sent = sent = sending.Task;
            }
        }

        if (sending is not null)
        {
            sending.SetResult(await SendAsync(value));
        }

        var shown = await sent;
        if (!shown)
        {
            lock (_lock)
            {
                // Unless another value has been sent since.
                if (_sent == sent)
                {
                    _sent = null;
                }
            }
        }

        return shown;
    }

    private async Task<bool> SendAsync(T value)
    {
        try
        {
            await send(value);
            Volatile.Write(ref _failing, 0);
            return true;
        }
        catch (Exception ex)
        {
            // The poll offers the value again twice a second while sending keeps failing (e.g. Stream Deck is gone), so
            // only the first failure of a streak is a warning with the whole exception.
            if (Interlocked.Exchange(ref _failing, 1) == 0)
            {
                LogHelper.Log(TracingLevel.WARN, $"{description} failed, to be retried on the next poll: {ex}");
            }
            else
            {
                LogHelper.Log(TracingLevel.DEBUG, $"{description} failed again: {ex.Message}");
            }

            return false;
        }
    }
}

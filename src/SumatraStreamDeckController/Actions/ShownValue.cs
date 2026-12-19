using BarRaider.SdTools;

namespace SumatraStreamDeckController.Actions;

/// <summary>
/// What a key or dial shows (an image state, the touch strip's values), so that an unchanged value isn't sent to
/// Stream Deck again on every state change, while one that failed to send is sent again when it is next offered.
/// <para>
/// The poller only offers a state again after a failure (see <see cref="ISumatraStateSource.Subscribe"/>), so a failure
/// has to be reported to it: <see cref="ShowAsync"/> returns false then, also to callers that skipped sending because
/// the same value was already on its way.
/// </para>
/// </summary>
/// <param name="send">Sends a value to Stream Deck.</param>
/// <param name="description">For the log, e.g. "PageDialAction: SetFeedback".</param>
internal sealed class ShownValue<T>(Func<T, Task> send, string description) where T : IEquatable<T>
{
    private readonly Lock _lock = new();
    private T? _value;

    /// <summary>Sending <see cref="_value"/>, or sent: true once it is shown; null when nothing is shown or the last send failed.</summary>
    private Task<bool>? _sent;

    /// <summary>1 while sending keeps failing, since the first failure after a success (or since the start).</summary>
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

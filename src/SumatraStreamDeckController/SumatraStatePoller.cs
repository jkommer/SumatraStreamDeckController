using BarRaider.SdTools;

namespace SumatraStreamDeckController;

/// <summary>
/// Keeps every key and dial that shows SumatraPDF's state up to date from one shared poll, so several of them on the
/// deck don't each ask SumatraPDF twice a second.
/// <para>
/// It polls only while something is subscribed, reads straight away after each command SumatraPDF accepts (so a
/// turned page shows without waiting for the next poll), and tells subscribers only when the state has changed.
/// </para>
/// </summary>
public sealed class SumatraStatePoller
{
    public static SumatraStatePoller Instance { get; } = new();

    /// <summary>How often SumatraPDF is read, to catch changes made with the mouse or keyboard.</summary>
    private static readonly TimeSpan _pollInterval = TimeSpan.FromMilliseconds(500);

    private readonly Lock _lock = new();
    private readonly List<Action<SumatraState>> _subscribers = [];
    private Timer? _timer;
    private SumatraState _state = SumatraState.None;
    private int _polling;
    private volatile bool _pollAgain;

    private SumatraStatePoller()
    {
        SumatraDdeClient.Instance.CommandExecuted += Refresh;
    }

    /// <summary>
    /// Calls <paramref name="onChanged"/> with the latest known state now, and again whenever it changes, from a
    /// background thread, until the returned subscription is disposed. Handlers must not block.
    /// </summary>
    public IDisposable Subscribe(Action<SumatraState> onChanged)
    {
        SumatraState current;
        lock (_lock)
        {
            _subscribers.Add(onChanged);
            _timer ??= new(_ => Refresh(), null, TimeSpan.Zero, _pollInterval);
            current = _state;
        }

        Notify(onChanged, current);
        return new Subscription(this, onChanged);
    }

    /// <summary>Reads SumatraPDF now, in the background. While a read is running, one more is done after it.</summary>
    public void Refresh()
    {
        lock (_lock)
        {
            if (_timer is null)
            {
                // Nobody is subscribed.
                return;
            }
        }

        if (Interlocked.Exchange(ref _polling, 1) == 1)
        {
            _pollAgain = true;
            return;
        }

        _ = PollAsync();
    }

    private async Task PollAsync()
    {
        try
        {
            do
            {
                _pollAgain = false;
                Publish(await SumatraStateReader.ReadAsync());
            }
            while (_pollAgain);
        }
        catch (Exception ex)
        {
            LogHelper.Log(TracingLevel.ERROR, $"Reading SumatraPDF's state failed: {ex}");
        }
        finally
        {
            Volatile.Write(ref _polling, 0);
        }
    }

    private void Publish(SumatraState state)
    {
        Action<SumatraState>[] subscribers;
        lock (_lock)
        {
            if (state == _state)
            {
                return;
            }

            _state = state;
            subscribers = [.. _subscribers];
        }

        foreach (var subscriber in subscribers)
        {
            Notify(subscriber, state);
        }
    }

    private static void Notify(Action<SumatraState> subscriber, SumatraState state)
    {
        try
        {
            subscriber(state);
        }
        catch (Exception ex)
        {
            LogHelper.Log(TracingLevel.ERROR, $"SumatraPDF state subscriber failed: {ex}");
        }
    }

    private void Unsubscribe(Action<SumatraState> onChanged)
    {
        lock (_lock)
        {
            _subscribers.Remove(onChanged);
            if (_subscribers.Count == 0)
            {
                _timer?.Dispose();
                _timer = null;
                _state = SumatraState.None;
            }
        }
    }

    private sealed class Subscription(SumatraStatePoller poller, Action<SumatraState> onChanged) : IDisposable
    {
        private int _disposed;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _disposed, 1) == 0)
            {
                poller.Unsubscribe(onChanged);
            }
        }
    }
}

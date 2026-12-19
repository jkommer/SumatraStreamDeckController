using BarRaider.SdTools;

namespace SumatraStreamDeckController;

/// <summary>
/// Keeps every key and dial that shows SumatraPDF's state up to date from one shared poll, so several of them on the
/// deck don't each ask SumatraPDF twice a second.
/// <para>
/// It polls only while something is subscribed, reads straight away after each command SumatraPDF accepts (so a
/// turned page shows without waiting for the next poll), and tells each subscriber only about states it hasn't been
/// shown yet: a changed state, or the same state again after showing it failed.
/// </para>
/// </summary>
public sealed class SumatraStatePoller : ISumatraStateSource
{
    /// <summary>
    /// Created on first use, not when the type is first touched: it needs the DDE client, whose creation starts the
    /// DDE thread, and tests that make their own poller must not start that.
    /// </summary>
    private static readonly Lazy<SumatraStatePoller> _instance =
        new(() => new(SumatraStateReader.Instance, SumatraDdeClient.Instance, TimeProvider.System));

    public static SumatraStatePoller Instance => _instance.Value;

    /// <summary>How often SumatraPDF is read, to catch changes made with the mouse or keyboard.</summary>
    private static readonly TimeSpan _pollInterval = TimeSpan.FromMilliseconds(500);

    private readonly ISumatraStateReader _reader;
    private readonly TimeProvider _time;
    private readonly Lock _lock = new();
    private readonly List<Subscriber> _subscribers = [];
    private ITimer? _timer;
    private SumatraState _state = SumatraState.None;

    /// <summary>A read is running; guarded by <see cref="_lock"/>, together with <see cref="_pollAgain"/>.</summary>
    private bool _polling;

    /// <summary>A refresh was asked for while a read was running, so one more read follows it.</summary>
    private bool _pollAgain;

    /// <summary>For tests: reads with <paramref name="reader"/>, refreshes after <paramref name="client"/>'s commands, and polls on <paramref name="time"/>'s timer.</summary>
    internal SumatraStatePoller(ISumatraStateReader reader, ISumatraClient client, TimeProvider time)
    {
        _reader = reader;
        _time = time;
        client.CommandExecuted += Refresh;
    }

    /// <inheritdoc/>
    public IDisposable Subscribe(Func<SumatraState, Task<bool>> show)
    {
        var subscriber = new Subscriber(show);
        SumatraState current;
        lock (_lock)
        {
            _subscribers.Add(subscriber);
            current = _state;
            subscriber.Shown = current;
            _timer ??= _time.CreateTimer(_ => Refresh(), null, TimeSpan.Zero, _pollInterval);
        }

        Show(subscriber, current);

        // A poll that finished meanwhile may have handed over its newer state before the one above: hand it over
        // again, so the newer one is the last one shown.
        SumatraState? latest;
        lock (_lock)
        {
            latest = subscriber.Shown;
        }

        if (latest is { } newer && newer != current)
        {
            Show(subscriber, newer);
        }

        return new Subscription(this, subscriber);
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

            if (_polling)
            {
                _pollAgain = true;
                return;
            }

            _polling = true;
        }

        _ = PollAsync();
    }

    private async Task PollAsync()
    {
        while (true)
        {
            try
            {
                Publish(await _reader.ReadAsync());
            }
            catch (Exception ex)
            {
                LogHelper.Log(TracingLevel.ERROR, $"Reading SumatraPDF's state failed: {ex}");
            }

            // Checking for another round and ending the poll happen under one lock, so a Refresh that comes in between
            // can't be lost: it either sees the poll still running and asks for another round, or starts a new poll.
            lock (_lock)
            {
                if (!_pollAgain || _timer is null)
                {
                    _polling = false;
                    _pollAgain = false;
                    return;
                }

                _pollAgain = false;
            }
        }
    }

    private void Publish(SumatraState state)
    {
        List<Subscriber> due = [];
        lock (_lock)
        {
            if (_timer is null)
            {
                // The last subscriber left while this was being read; the next one starts afresh.
                return;
            }

            _state = state;
            foreach (var subscriber in _subscribers)
            {
                if (subscriber.Shown != state)
                {
                    subscriber.Shown = state;
                    due.Add(subscriber);
                }
            }
        }

        foreach (var subscriber in due)
        {
            Show(subscriber, state);
        }
    }

    /// <summary>
    /// Hands <paramref name="state"/> to <paramref name="subscriber"/> without waiting for it to be shown. If showing it
    /// fails, the subscriber is marked as not having it, so the next poll offers it again.
    /// </summary>
    private void Show(Subscriber subscriber, SumatraState state)
    {
        Task<bool> shown;
        try
        {
            shown = subscriber.Handler(state);
        }
        catch (Exception ex)
        {
            LogHelper.Log(TracingLevel.ERROR, $"SumatraPDF state subscriber failed: {ex}");
            shown = Task.FromResult(false);
        }

        if (shown.IsCompletedSuccessfully && shown.Result)
        {
            return;
        }

        shown.ContinueWith(task =>
        {
            if (task.IsCompletedSuccessfully && task.Result)
            {
                return;
            }

            if (task.IsFaulted)
            {
                LogHelper.Log(TracingLevel.ERROR, $"SumatraPDF state subscriber failed: {task.Exception}");
            }

            lock (_lock)
            {
                // Unless a newer state has been handed over since, which then is the one to show.
                if (subscriber.Shown == state)
                {
                    subscriber.Shown = null;
                }
            }
        }, CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
    }

    private void Unsubscribe(Subscriber subscriber)
    {
        lock (_lock)
        {
            _subscribers.Remove(subscriber);
            if (_subscribers.Count == 0)
            {
                _timer?.Dispose();
                _timer = null;
                _state = SumatraState.None;
            }
        }
    }

    private sealed class Subscriber(Func<SumatraState, Task<bool>> show)
    {
        public Func<SumatraState, Task<bool>> Handler { get; } = show;

        /// <summary>The state last handed to the subscriber and not known to have failed; null if none. Guarded by the poller's lock.</summary>
        public SumatraState? Shown { get; set; }
    }

    private sealed class Subscription(SumatraStatePoller poller, Subscriber subscriber) : IDisposable
    {
        private int _disposed;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _disposed, 1) == 0)
            {
                poller.Unsubscribe(subscriber);
            }
        }
    }
}

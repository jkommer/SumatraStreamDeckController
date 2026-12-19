using BarRaider.SdTools;
using SumatraStreamDeckController.Dde;

namespace SumatraStreamDeckController.Actions;

/// <summary>
/// Turns dial ticks into one-step SumatraPDF commands, one at a time.
/// <para>
/// Only one command from a pump is ever in flight. Ticks that arrive meanwhile are added to a pending count, so
/// turning back cancels steps not yet sent, and the count is capped at <see cref="MaxPending"/> so a fast spin
/// against a slow SumatraPDF can't keep it turning pages long after the dial stopped.
/// </para>
/// </summary>
/// <param name="client">Where the commands go.</param>
/// <param name="forward">Command for one clockwise step.</param>
/// <param name="backward">Command for one anticlockwise step.</param>
/// <param name="maxPending">Most steps that can wait in either direction, until <see cref="MaxPending"/> changes it.</param>
/// <param name="onFailure">Called when a command fails; the steps still pending are dropped.</param>
public sealed class TickPump(ISumatraClient client, string forward, string backward, int maxPending, Func<Task> onFailure)
{
    private readonly Lock _lock = new();
    private int _pending;
    private bool _running;

    /// <summary>
    /// Most steps that can wait in either direction (at least 1). A dial's settings can change it while it is in use;
    /// steps already pending above a lowered limit are trimmed by the next tick.
    /// </summary>
    public int MaxPending
    {
        get => Volatile.Read(ref field);
        set => Volatile.Write(ref field, Math.Max(1, value));
    } = Math.Max(1, maxPending);

    public void Add(int ticks)
    {
        lock (_lock)
        {
            var max = MaxPending;
            _pending = Math.Clamp(_pending + ticks, -max, max);

            if (_running || _pending == 0)
            {
                return;
            }

            _running = true;
        }

        _ = RunAsync();
    }

    /// <summary>Drops the steps not yet sent, e.g. pages that were meant for a file that has just been left.</summary>
    public void Clear()
    {
        lock (_lock)
        {
            _pending = 0;
        }
    }

    private async Task RunAsync()
    {
        try
        {
            while (true)
            {
                int step;

                lock (_lock)
                {
                    if (_pending == 0)
                    {
                        _running = false;
                        return;
                    }

                    step = Math.Sign(_pending);
                    _pending -= step;
                }

                if (await client.ExecuteAsync(step > 0 ? forward : backward))
                {
                    continue;
                }

                Stop();
                await onFailure();
                return;
            }
        }
        catch (Exception ex)
        {
            LogHelper.Log(TracingLevel.ERROR, $"TickPump: {ex}");
            Stop();
        }
    }

    private void Stop()
    {
        lock (_lock)
        {
            _pending = 0;
            _running = false;
        }
    }
}

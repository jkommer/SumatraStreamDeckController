using BarRaider.SdTools;
using SumatraStreamDeckController.Dde;

namespace SumatraStreamDeckController.State;

/// <summary>
/// Reads SumatraPDF's state: asked over DDE on 3.7+, otherwise read from its window. Called by one poll at a time.
/// </summary>
public sealed class SumatraStateReader : ISumatraStateReader
{
    private static readonly Lazy<SumatraStateReader> _instance = new(() => new(SumatraDdeClient.Instance, DesktopSumatraWindows.Instance, TimeProvider.System));

    public static SumatraStateReader Instance => _instance.Value;

    /// <summary>
    /// How long to leave a SumatraPDF window that didn't answer a request alone before asking again, in case it was
    /// only busy. Each unanswered request costs the conversation (see <see cref="SumatraDdeClient"/>), so a SumatraPDF
    /// before 3.7 must not be asked on every poll.
    /// </summary>
    private static readonly TimeSpan _retryRequestsAfter = TimeSpan.FromSeconds(15);

    private readonly ISumatraClient _client;
    private readonly ISumatraWindows _windows;
    private readonly TimeProvider _time;
    private IntPtr _unansweredWindow;
    private IntPtr _reportedWindow;
    private DateTimeOffset _retryRequestsAt;

    internal SumatraStateReader(ISumatraClient client, ISumatraWindows windows, TimeProvider time)
    {
        _client = client;
        _windows = windows;
        _time = time;
    }

    public async Task<SumatraState> ReadAsync()
    {
        // Without a SumatraPDF window there's nothing to read, and checking first keeps the poll from making DDE
        // broadcast a connection request to every top-level window twice a second while SumatraPDF is closed.
        var topmost = _windows.FindWindow();

        if (topmost == IntPtr.Zero)
        {
            return SumatraState.None;
        }

        // If several SumatraPDF windows are open, read the one our DDE commands go to, so the keys and dials match what
        // they control. Before the first DDE conversation that isn't known yet, so assume the topmost window: DDE will
        // most likely connect to that one.
        var window = TargetWindow(topmost);

        // A newly started SumatraPDF has a different window, so it is asked straight away.
        if (window == _unansweredWindow && _time.GetUtcNow() < _retryRequestsAt)
        {
            return _windows.Read(TargetWindow(topmost));
        }

        var reply = await _client.RequestAsync("[GetFileState]");

        if (reply is not null)
        {
            _unansweredWindow = IntPtr.Zero;
            return SumatraState.ParseFileState(reply);
        }

        // Without an existing conversation, the request may have connected to a different window than we assumed.
        // Remember the window that was actually asked, so the next poll doesn't ask it again.
        var asked = _client.ConnectedWindow;
        var unanswered = asked != IntPtr.Zero ? asked : window;

        // Log this only once per window: SumatraPDF before 3.7 never answers, so it would otherwise repeat on every retry.
        if (unanswered != _reportedWindow)
        {
            _reportedWindow = unanswered;
            LogHelper.Log(TracingLevel.INFO, "SumatraPDF didn't answer [GetFileState] (before 3.7?); reading its window instead");
        }

        _unansweredWindow = unanswered;
        _retryRequestsAt = _time.GetUtcNow() + _retryRequestsAfter;

        // Read the window the request actually reached, which may not be the one we assumed. The next command may still go
        // to a different window: the unanswered request closed the conversation, so that command has to reconnect, most
        // likely to the window in front (see README).
        return _windows.Read(TargetWindow(topmost));
    }

    /// <summary>The window DDE last talked to while it is still open, else <paramref name="topmost"/>.</summary>
    private IntPtr TargetWindow(IntPtr topmost)
    {
        var connected = _client.ConnectedWindow;
        return _windows.IsFrame(connected) ? connected : topmost;
    }
}

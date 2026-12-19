using BarRaider.SdTools;

namespace SumatraStreamDeckController;

/// <summary>
/// Reads SumatraPDF's state: asked over DDE on 3.7+, otherwise read from its window. Called by one poll at a time.
/// </summary>
public sealed class SumatraStateReader : ISumatraStateReader
{
    /// <summary>Created on first use, so that touching the type (as tests do) doesn't start the DDE client.</summary>
    private static readonly Lazy<SumatraStateReader> _instance =
        new(() => new(SumatraDdeClient.Instance, DesktopSumatraWindows.Instance, TimeProvider.System));

    public static SumatraStateReader Instance => _instance.Value;

    /// <summary>
    /// How long to leave a SumatraPDF window that didn't answer a request alone before asking again, in case it was
    /// only busy. Each unanswered request costs the conversation (see <see cref="SumatraDdeClient"/>), so a SumatraPDF
    /// before 3.7 must not be asked on every poll.
    /// </summary>
    private static readonly TimeSpan _retryRequestsAfter = TimeSpan.FromMinutes(1);

    private readonly ISumatraClient _client;
    private readonly ISumatraWindows _windows;
    private readonly TimeProvider _time;
    private IntPtr _unansweredWindow;
    private IntPtr _reportedWindow;
    private DateTimeOffset _retryRequestsAt;

    /// <summary>For tests: asks <paramref name="client"/>, looks at <paramref name="windows"/>, and goes by <paramref name="time"/>'s clock.</summary>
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

        // With several SumatraPDF windows open, the one DDE talks to: while the conversation holds, the commands go
        // there, so that is the one to show. Before the first conversation, the topmost one, which is the one DDE
        // would most likely connect to.
        var window = ShownWindow(topmost);

        // A newly started SumatraPDF has a different window, so it is asked straight away.
        if (window != _unansweredWindow || _time.GetUtcNow() >= _retryRequestsAt)
        {
            var reply = await _client.RequestAsync("[GetFileState]");
            if (reply is not null)
            {
                _unansweredWindow = IntPtr.Zero;
                return SumatraState.ParseFileState(reply);
            }

            // The window the request went to: without a conversation it may have connected to another one than
            // expected, and remembering that one keeps it from being asked again on the next poll.
            var asked = _client.ConnectedWindow;
            var unanswered = asked != IntPtr.Zero ? asked : window;

            // Once per window, not once a minute: on a SumatraPDF before 3.7 this is how it always is.
            if (unanswered != _reportedWindow)
            {
                _reportedWindow = unanswered;
                LogHelper.Log(TracingLevel.INFO, "SumatraPDF didn't answer [GetFileState] (before 3.7?); reading its window instead");
            }

            _unansweredWindow = unanswered;
            _retryRequestsAt = _time.GetUtcNow() + _retryRequestsAfter;
        }

        // The request may have connected to another window than expected; read the one it reached. An unanswered
        // request drops the conversation, so this is not necessarily the one the next command goes to: that one
        // reconnects, most likely to the window in front (see README).
        return _windows.Read(ShownWindow(topmost));
    }

    /// <summary>The window DDE last talked to while it is still open, else <paramref name="topmost"/>.</summary>
    private IntPtr ShownWindow(IntPtr topmost)
    {
        var connected = _client.ConnectedWindow;
        return _windows.IsFrame(connected) ? connected : topmost;
    }
}

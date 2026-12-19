using System.Globalization;
using BarRaider.SdTools;
using BarRaider.SdTools.Payloads;

namespace SumatraStreamDeckController.Actions;

/// <summary>
/// A dial for reading: turn for pages, press and turn for files, press (without turning) or tap for fullscreen.
/// The touch strip shows the current file, the page and a bar for how far through the file it is.
/// </summary>
[PluginActionId("com.jkommer.sumatra.pagedial")]
public class PageDialAction : EncoderBase
{
    private const string PressCommand = "[CmdToggleFullscreen]";

    /// <summary>Longest file name shown; the touch strip clips longer ones without any sign.</summary>
    private const int MaxTitleLength = 18;

    private readonly TickPump _pages;
    private readonly TickPump _files;
    private readonly IDisposable _subscription;

    /// <summary>
    /// Set when the dial is turned while held, so letting go doesn't also toggle fullscreen. Stream Deck sends the
    /// press first and can't know a turn will follow, which is why the press command waits for the release.
    /// </summary>
    private volatile bool _turnedWhilePressed;

    public PageDialAction(ISDConnection connection, InitialPayload payload) : base(connection, payload)
    {
        _pages = new("[CmdGoToNextPage]", "[CmdGoToPrevPage]", maxPending: 10, ShowAlertAsync);
        // Opening a file is slow and moving past several by accident is annoying, so allow little backlog.
        _files = new("[CmdOpenNextFileInFolder]", "[CmdOpenPrevFileInFolder]", maxPending: 2, ShowAlertAsync);
        _subscription = SumatraStatePoller.Instance.Subscribe(state => _ = ShowAsync(state));
    }

    public override void DialRotate(DialRotatePayload payload)
    {
        if (payload.IsDialPressed)
        {
            _turnedWhilePressed = true;
            // Pages still waiting were meant for the file being left.
            _pages.Clear();
            _files.Add(payload.Ticks);
        }
        else
        {
            _pages.Add(payload.Ticks);
        }
    }

    public override void DialDown(DialPayload payload) => _turnedWhilePressed = false;

    public override void DialUp(DialPayload payload)
    {
        if (!_turnedWhilePressed)
        {
            _ = SendPressAsync();
        }
    }

    public override void TouchPress(TouchpadPressPayload payload) => _ = SendPressAsync();

    private Task SendPressAsync() => Connection.SendToSumatraAsync(PressCommand, nameof(PageDialAction));

    private Task ShowAlertAsync() => Connection.TryShowAlertAsync(nameof(PageDialAction));

    private async Task ShowAsync(SumatraState state)
    {
        try
        {
            var open = state != SumatraState.None;
            var progress = state.PageCount > 0 && state.PageNumber > 0 ? state.PageNumber * 100.0 / state.PageCount : 0;

            await Connection.SetFeedbackAsync(new Dictionary<string, string>
            {
                ["title"] = open ? Shorten(state.FileName) : "SumatraPDF",
                ["value"] = !open ? "" : state.PageCount > 0 ? $"{state.Page} / {state.PageCount}" : state.Page,
                ["indicator"] = progress.ToString("0.##", CultureInfo.InvariantCulture),
            });
        }
        catch (Exception ex)
        {
            LogHelper.Log(TracingLevel.ERROR, $"{nameof(PageDialAction)}: SetFeedback failed: {ex}");
        }
    }

    private static string Shorten(string text) => text.Length <= MaxTitleLength ? text : text[..(MaxTitleLength - 1)] + "…";

    public override void ReceivedSettings(ReceivedSettingsPayload payload) { }
    public override void ReceivedGlobalSettings(ReceivedGlobalSettingsPayload payload) { }
    public override void OnTick() { }
    public override void Dispose() => _subscription.Dispose();
}

using System.Globalization;
using BarRaider.SdTools;
using BarRaider.SdTools.Payloads;
using Newtonsoft.Json.Linq;
using SumatraStreamDeckController.Dde;
using SumatraStreamDeckController.State;

namespace SumatraStreamDeckController.Actions;

/// <summary>
/// A dial for reading. Turning it changes the page, and turning it while pressed changes the file. Pressing it without
/// turning, or tapping the touch strip, runs the press action (fullscreen by default). The touch strip shows the
/// current file, the page and a bar for how far through the file it is.
/// </summary>
[PluginActionId("com.jkommer.sumatra.pagedial")]
public class PageDialAction : EncoderBase
{
    internal const string NextPage = "[CmdGoToNextPage]";
    internal const string PreviousPage = "[CmdGoToPrevPage]";
    internal const string NextFile = "[CmdOpenNextFileInFolder]";
    internal const string PreviousFile = "[CmdOpenPrevFileInFolder]";
    internal const string DefaultPressCommand = "[CmdToggleFullscreen]";

    internal const string MaxPagesKey = "maxPages";
    internal const string MaxFilesKey = "maxFiles";
    internal const int DefaultMaxPages = 10;
    // Opening a file is slow and moving past several by accident is annoying, so allow little backlog by default.
    internal const int DefaultMaxFiles = 2;
    internal const int MaxPagesLimit = 50;
    internal const int MaxFilesLimit = 10;

    /// <summary>The press actions the property inspector offers, by their setting value.</summary>
    private static readonly IReadOnlyDictionary<string, string> _pressChoices = new Dictionary<string, string>
    {
        ["fullscreen"] = DefaultPressCommand,
        ["presentation"] = "[CmdTogglePresentationMode]",
        ["firstpage"] = "[CmdGoToFirstPage]",
    };

    /// <summary>Longest file name shown; the touch strip clips longer ones without any sign.</summary>
    private const int MaxTitleLength = 18;

    private readonly ISumatraClient _client;
    private readonly TickPump _pages;
    private readonly TickPump _files;
    private readonly IDisposable _subscription;

    /// <summary>The press action's command, or null when the settings say to do nothing.</summary>
    private volatile string? _pressCommand = DefaultPressCommand;

    /// <summary>
    /// Set when the dial is turned while held, so letting go doesn't also run the press action. Stream Deck sends the
    /// press first and can't know a turn will follow, which is why the press command waits for the release.
    /// </summary>
    private volatile bool _turnedWhilePressed;

    public PageDialAction(ISDConnection connection, InitialPayload payload)
        : this(connection, payload, SumatraDdeClient.Instance, SumatraStatePoller.Instance)
    {
    }

    /// <summary>
    /// For tests: as the other constructor, but sending to <paramref name="client"/> and showing the state from
    /// <paramref name="states"/> instead of the shared <see cref="SumatraDdeClient.Instance"/> and <see cref="SumatraStatePoller.Instance"/>.
    /// </summary>
    internal PageDialAction(ISDConnection connection, InitialPayload payload, ISumatraClient client, ISumatraStateSource states)
        : base(connection, payload)
    {
        _client = client;
        _pages = new(client, NextPage, PreviousPage, DefaultMaxPages, ShowAlertAsync);
        _files = new(client, NextFile, PreviousFile, DefaultMaxFiles, ShowAlertAsync);
        ApplySettings(payload.Settings);

        ShownValue<(string Title, string Value, string Indicator)> feedback = new(values => Connection.SetFeedbackAsync(new Dictionary<string, string>
        {
            ["title"] = values.Title,
            ["value"] = values.Value,
            ["indicator"] = values.Indicator,
        }), $"{nameof(PageDialAction)}: SetFeedback");

        _subscription = states.Subscribe(state => feedback.ShowAsync(CreateFeedback(state)));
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

    /// <summary>Runs the press action; does nothing (and shows no alert) when the settings turn it off.</summary>
    private Task SendPressAsync() => _pressCommand is { } command ? Connection.SendToSumatraAsync(_client, command, nameof(PageDialAction)) : Task.CompletedTask;

    private void ApplySettings(JObject? settings)
    {
        _pressCommand = DialSettings.PressCommand(settings, _pressChoices, DefaultPressCommand);
        _pages.MaxPending = DialSettings.Limit(settings, MaxPagesKey, DefaultMaxPages, MaxPagesLimit);
        _files.MaxPending = DialSettings.Limit(settings, MaxFilesKey, DefaultMaxFiles, MaxFilesLimit);
    }

    private Task ShowAlertAsync() => Connection.TryShowAlertAsync(nameof(PageDialAction));

    /// <summary>The touch strip's title, value and progress bar (0-100) for <paramref name="state"/>.</summary>
    internal static (string Title, string Value, string Indicator) CreateFeedback(SumatraState state)
    {
        var open = state != SumatraState.None;
        var progress = state.PageCount > 0 && state.PageNumber > 0 ? state.PageNumber * 100.0 / state.PageCount : 0;

        return (
            Title: open ? Shorten(state.FileName) : "SumatraPDF",
            Value: !open ? "" : state.PageCount > 0 ? $"{state.Page} / {state.PageCount}" : state.Page,
            Indicator: progress.ToString("0.##", CultureInfo.InvariantCulture));
    }

    private static string Shorten(string text) => text.Length <= MaxTitleLength ? text : text[..(MaxTitleLength - 1)] + "…";

    public override void ReceivedSettings(ReceivedSettingsPayload payload) => ApplySettings(payload.Settings);
    public override void ReceivedGlobalSettings(ReceivedGlobalSettingsPayload payload) { }
    public override void OnTick() { }
    public override void Dispose() => _subscription.Dispose();
}

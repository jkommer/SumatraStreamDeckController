using System.Globalization;
using BarRaider.SdTools;
using BarRaider.SdTools.Payloads;
using Newtonsoft.Json.Linq;
using SumatraStreamDeckController.Dde;
using SumatraStreamDeckController.State;

namespace SumatraStreamDeckController.Actions;

/// <summary>
/// A dial for zoom. Turning it zooms in or out. Pressing it, or tapping the touch strip, runs the press action (fit the
/// page to the window by default). The touch strip shows the zoom (SumatraPDF 3.7+; older versions can't report it).
/// </summary>
[PluginActionId("com.jkommer.sumatra.zoomdial")]
public class ZoomDialAction : EncoderBase
{
    internal const string ZoomIn = "[CmdZoomIn]";
    internal const string ZoomOut = "[CmdZoomOut]";
    internal const string DefaultPressCommand = "[CmdZoomFitPage]";

    internal const string MaxStepsKey = "maxSteps";
    // Each zoom step re-renders the page, so keep the backlog small by default.
    internal const int DefaultMaxSteps = 4;
    internal const int MaxStepsLimit = 20;

    /// <summary>The press actions the property inspector offers, by their setting value.</summary>
    private static readonly IReadOnlyDictionary<string, string> _pressChoices = new Dictionary<string, string>
    {
        ["fitpage"] = DefaultPressCommand,
        ["fitwidth"] = "[CmdZoomFitWidth]",
        ["fitcontent"] = "[CmdZoomFitContent]",
    };

    private readonly ISumatraClient _client;
    private readonly TickPump _zoom;
    private readonly IDisposable _subscription;

    /// <summary>The press action's command, or null when the settings say to do nothing.</summary>
    private volatile string? _pressCommand = DefaultPressCommand;

    public ZoomDialAction(ISDConnection connection, InitialPayload payload)
        : this(connection, payload, SumatraDdeClient.Instance, SumatraStatePoller.Instance)
    {
    }

    internal ZoomDialAction(ISDConnection connection, InitialPayload payload, ISumatraClient client, ISumatraStateSource states)
        : base(connection, payload)
    {
        _client = client;
        _zoom = new(client, ZoomIn, ZoomOut, DefaultMaxSteps, () => Connection.TryShowAlertAsync(nameof(ZoomDialAction)));

        ApplySettings(payload.Settings);

        ShownValue<string> feedback = new(zoom => Connection.SetFeedbackAsync(new Dictionary<string, string>
        {
            ["title"] = "Zoom",
            ["value"] = zoom,
        }), $"{nameof(ZoomDialAction)}: SetFeedback");

        // Only the zoom is shown, so a turned page doesn't send the same feedback again.
        _subscription = states.Subscribe(state => feedback.ShowAsync(Describe(state.Zoom)));
    }

    public override void DialRotate(DialRotatePayload payload) => _zoom.Add(payload.Ticks);
    public override void DialDown(DialPayload payload) => _ = SendPressAsync();
    public override void TouchPress(TouchpadPressPayload payload) => _ = SendPressAsync();

    /// <summary>Runs the press action; does nothing (and shows no alert) when the settings turn it off.</summary>
    private Task SendPressAsync() => _pressCommand is { } command ? Connection.SendToSumatraAsync(_client, command, nameof(ZoomDialAction)) : Task.CompletedTask;

    private void ApplySettings(JObject? settings)
    {
        _pressCommand = DialSettings.PressCommand(settings, _pressChoices, DefaultPressCommand);
        _zoom.MaxPending = DialSettings.Limit(settings, MaxStepsKey, DefaultMaxSteps, MaxStepsLimit);
    }

    internal static string Describe(double? zoom) => zoom switch
    {
        null => "",
        SumatraState.ZoomFitPage => "Fit page",
        SumatraState.ZoomFitWidth => "Fit width",
        SumatraState.ZoomFitContent => "Fit content",
        > 0 => $"{zoom.Value.ToString("0.#", CultureInfo.InvariantCulture)}%",
        _ => "",
    };

    public override void DialUp(DialPayload payload) { }
    public override void ReceivedSettings(ReceivedSettingsPayload payload) => ApplySettings(payload.Settings);
    public override void ReceivedGlobalSettings(ReceivedGlobalSettingsPayload payload) { }
    public override void OnTick() { }
    public override void Dispose() => _subscription.Dispose();
}

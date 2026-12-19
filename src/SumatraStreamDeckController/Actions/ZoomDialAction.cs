using System.Globalization;
using BarRaider.SdTools;
using BarRaider.SdTools.Payloads;

namespace SumatraStreamDeckController.Actions;

/// <summary>
/// A dial for zoom: turn to zoom in or out, press or tap to fit the page to the window. The touch strip shows the zoom
/// (SumatraPDF 3.7+; older versions can't report it).
/// </summary>
[PluginActionId("com.jkommer.sumatra.zoomdial")]
public class ZoomDialAction : EncoderBase
{
    private const string PressCommand = "[CmdZoomFitPage]";

    private readonly ISumatraClient _client;
    private readonly TickPump _zoom;
    private readonly ShownValue<string> _feedback;
    private readonly IDisposable _subscription;

    public ZoomDialAction(ISDConnection connection, InitialPayload payload)
        : this(connection, payload, SumatraDdeClient.Instance, SumatraStatePoller.Instance)
    {
    }

    /// <summary>
    /// For tests: as the other constructor, but sending to <paramref name="client"/> and showing the state from
    /// <paramref name="states"/> instead of the shared <see cref="SumatraDdeClient.Instance"/> and <see cref="SumatraStatePoller.Instance"/>.
    /// </summary>
    internal ZoomDialAction(ISDConnection connection, InitialPayload payload, ISumatraClient client, ISumatraStateSource states)
        : base(connection, payload)
    {
        _client = client;
        // Each zoom step re-renders the page, so keep the backlog small.
        _zoom = new(client, "[CmdZoomIn]", "[CmdZoomOut]", maxPending: 4, () => Connection.TryShowAlertAsync(nameof(ZoomDialAction)));
        _feedback = new(zoom => Connection.SetFeedbackAsync(new Dictionary<string, string>
        {
            ["title"] = "Zoom",
            ["value"] = zoom,
        }), $"{nameof(ZoomDialAction)}: SetFeedback");
        // Only the zoom is shown, so a turned page doesn't send the same feedback again.
        _subscription = states.Subscribe(state => _feedback.ShowAsync(Describe(state.Zoom)));
    }

    public override void DialRotate(DialRotatePayload payload) => _zoom.Add(payload.Ticks);
    public override void DialDown(DialPayload payload) => _ = Connection.SendToSumatraAsync(_client, PressCommand, nameof(ZoomDialAction));
    public override void TouchPress(TouchpadPressPayload payload) => _ = Connection.SendToSumatraAsync(_client, PressCommand, nameof(ZoomDialAction));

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
    public override void ReceivedSettings(ReceivedSettingsPayload payload) { }
    public override void ReceivedGlobalSettings(ReceivedGlobalSettingsPayload payload) { }
    public override void OnTick() { }
    public override void Dispose() => _subscription.Dispose();
}

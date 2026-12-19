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

    private readonly TickPump _zoom;
    private readonly IDisposable _subscription;

    public ZoomDialAction(ISDConnection connection, InitialPayload payload) : base(connection, payload)
    {
        // Each zoom step re-renders the page, so keep the backlog small.
        _zoom = new("[CmdZoomIn]", "[CmdZoomOut]", maxPending: 4, () => Connection.TryShowAlertAsync(nameof(ZoomDialAction)));
        _subscription = SumatraStatePoller.Instance.Subscribe(state => _ = ShowAsync(state));
    }

    public override void DialRotate(DialRotatePayload payload) => _zoom.Add(payload.Ticks);
    public override void DialDown(DialPayload payload) => _ = Connection.SendToSumatraAsync(PressCommand, nameof(ZoomDialAction));
    public override void TouchPress(TouchpadPressPayload payload) => _ = Connection.SendToSumatraAsync(PressCommand, nameof(ZoomDialAction));

    private async Task ShowAsync(SumatraState state)
    {
        try
        {
            await Connection.SetFeedbackAsync(new Dictionary<string, string>
            {
                ["title"] = "Zoom",
                ["value"] = Describe(state.Zoom),
            });
        }
        catch (Exception ex)
        {
            LogHelper.Log(TracingLevel.ERROR, $"{nameof(ZoomDialAction)}: SetFeedback failed: {ex}");
        }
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
    public override void ReceivedSettings(ReceivedSettingsPayload payload) { }
    public override void ReceivedGlobalSettings(ReceivedGlobalSettingsPayload payload) { }
    public override void OnTick() { }
    public override void Dispose() => _subscription.Dispose();
}

using BarRaider.SdTools;
using SumatraStreamDeckController.State;

namespace SumatraStreamDeckController.Actions;

/// <summary>Two pages side by side, starting with pages 1 and 2.</summary>
[PluginActionId("com.jkommer.sumatra.facingview")]
public class FacingViewAction(ISDConnection connection, InitialPayload payload) : LayoutKeyAction(connection, payload)
{
    protected override string Command => "[CmdFacingView]";
    protected override SumatraLayout Layout => SumatraLayout.Facing;
}

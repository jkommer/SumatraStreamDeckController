using BarRaider.SdTools;
using SumatraStreamDeckController.State;

namespace SumatraStreamDeckController.Actions;

[PluginActionId("com.jkommer.sumatra.singlepageview")]
public class SinglePageViewAction(ISDConnection connection, InitialPayload payload) : LayoutKeyAction(connection, payload)
{
    protected override string Command => "[CmdSinglePageView]";
    protected override SumatraLayout Layout => SumatraLayout.SinglePage;
}

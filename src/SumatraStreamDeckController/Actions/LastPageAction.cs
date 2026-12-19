using BarRaider.SdTools;

namespace SumatraStreamDeckController.Actions;

[PluginActionId("com.jkommer.sumatra.lastpage")]
public class LastPageAction(ISDConnection connection, InitialPayload payload) : SumatraKeyAction(connection, payload)
{
    protected override string Command => "[CmdGoToLastPage]";
}

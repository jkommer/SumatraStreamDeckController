using BarRaider.SdTools;

namespace SumatraStreamDeckController.Actions;

[PluginActionId("com.jkommer.sumatra.nextpage")]
public class NextPageAction(ISDConnection connection, InitialPayload payload) : SumatraKeyAction(connection, payload)
{
    protected override string Command => "[CmdGoToNextPage]";
}

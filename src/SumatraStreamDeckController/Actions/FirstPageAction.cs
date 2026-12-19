using BarRaider.SdTools;

namespace SumatraStreamDeckController.Actions;

[PluginActionId("com.jkommer.sumatra.firstpage")]
public class FirstPageAction(ISDConnection connection, InitialPayload payload) : SumatraKeyAction(connection, payload)
{
    protected override string Command => "[CmdGoToFirstPage]";
}

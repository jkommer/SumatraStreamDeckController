using BarRaider.SdTools;

namespace SumatraStreamDeckController.Actions;

[PluginActionId("com.jkommer.sumatra.previoustab")]
public class PreviousTabAction(ISDConnection connection, InitialPayload payload) : SumatraKeyAction(connection, payload)
{
    protected override string Command => "[CmdPrevTab]";
}

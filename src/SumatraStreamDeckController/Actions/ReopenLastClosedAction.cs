using BarRaider.SdTools;

namespace SumatraStreamDeckController.Actions;

/// <summary>Reopens the last file closed since SumatraPDF started (SumatraPDF doesn't remember them across restarts).</summary>
[PluginActionId("com.jkommer.sumatra.reopenlastclosed")]
public class ReopenLastClosedAction(ISDConnection connection, InitialPayload payload) : SumatraKeyAction(connection, payload)
{
    protected override string Command => "[CmdReopenLastClosedFile]";
}

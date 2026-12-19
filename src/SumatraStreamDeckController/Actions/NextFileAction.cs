using BarRaider.SdTools;

namespace SumatraStreamDeckController.Actions;

/// <summary>Opens the next file in the current file's folder, in SumatraPDF's own order.</summary>
[PluginActionId("com.jkommer.sumatra.nextfile")]
public class NextFileAction(ISDConnection connection, InitialPayload payload) : SumatraKeyAction(connection, payload)
{
    protected override string Command => "[CmdOpenNextFileInFolder]";
}

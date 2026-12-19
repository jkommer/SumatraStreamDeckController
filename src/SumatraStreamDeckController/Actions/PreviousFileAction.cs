using BarRaider.SdTools;

namespace SumatraStreamDeckController.Actions;

/// <summary>Opens the previous file in the current file's folder, in SumatraPDF's own order.</summary>
[PluginActionId("com.jkommer.sumatra.previousfile")]
public class PreviousFileAction(ISDConnection connection, InitialPayload payload) : SumatraKeyAction(connection, payload)
{
    protected override string Command => "[CmdOpenPrevFileInFolder]";
}

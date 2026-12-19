using BarRaider.SdTools;

namespace SumatraStreamDeckController.Actions;

/// <summary>Toggles right-to-left page order for two-page views.</summary>
[PluginActionId("com.jkommer.sumatra.mangamode")]
public class MangaModeAction(ISDConnection connection, InitialPayload payload) : SumatraKeyAction(connection, payload)
{
    protected override string Command => "[CmdToggleMangaMode]";
}

using BarRaider.SdTools;

namespace SumatraStreamDeckController.Actions;

/// <summary>Toggles right-to-left page order for two-page views.</summary>
[PluginActionId("com.jkommer.sumatra.mangamode")]
public class MangaModeAction(ISDConnection connection, InitialPayload payload) : SumatraKeyAction(connection, payload)
{
    protected override string Command => "[CmdToggleMangaMode]";
}

[PluginActionId("com.jkommer.sumatra.firstpage")]
public class FirstPageAction(ISDConnection connection, InitialPayload payload) : SumatraKeyAction(connection, payload)
{
    protected override string Command => "[CmdGoToFirstPage]";
}

[PluginActionId("com.jkommer.sumatra.lastpage")]
public class LastPageAction(ISDConnection connection, InitialPayload payload) : SumatraKeyAction(connection, payload)
{
    protected override string Command => "[CmdGoToLastPage]";
}

/// <summary>Reopens the last file closed since SumatraPDF started (SumatraPDF doesn't remember them across restarts).</summary>
[PluginActionId("com.jkommer.sumatra.reopenlastclosed")]
public class ReopenLastClosedAction(ISDConnection connection, InitialPayload payload) : SumatraKeyAction(connection, payload)
{
    protected override string Command => "[CmdReopenLastClosedFile]";
}

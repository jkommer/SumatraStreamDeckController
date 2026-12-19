using BarRaider.SdTools;

namespace SumatraStreamDeckController.Actions;

[PluginActionId("com.jkommer.sumatra.nextpage")]
public class NextPageAction(ISDConnection connection, InitialPayload payload) : SumatraKeyAction(connection, payload)
{
    protected override string Command => "[CmdGoToNextPage]";
}

[PluginActionId("com.jkommer.sumatra.previouspage")]
public class PreviousPageAction(ISDConnection connection, InitialPayload payload) : SumatraKeyAction(connection, payload)
{
    protected override string Command => "[CmdGoToPrevPage]";
}

/// <summary>Opens the next file in the current file's folder, in SumatraPDF's own order.</summary>
[PluginActionId("com.jkommer.sumatra.nextfile")]
public class NextFileAction(ISDConnection connection, InitialPayload payload) : SumatraKeyAction(connection, payload)
{
    protected override string Command => "[CmdOpenNextFileInFolder]";
}

/// <summary>Opens the previous file in the current file's folder, in SumatraPDF's own order.</summary>
[PluginActionId("com.jkommer.sumatra.previousfile")]
public class PreviousFileAction(ISDConnection connection, InitialPayload payload) : SumatraKeyAction(connection, payload)
{
    protected override string Command => "[CmdOpenPrevFileInFolder]";
}

[PluginActionId("com.jkommer.sumatra.nexttab")]
public class NextTabAction(ISDConnection connection, InitialPayload payload) : SumatraKeyAction(connection, payload)
{
    protected override string Command => "[CmdNextTab]";
}

[PluginActionId("com.jkommer.sumatra.previoustab")]
public class PreviousTabAction(ISDConnection connection, InitialPayload payload) : SumatraKeyAction(connection, payload)
{
    protected override string Command => "[CmdPrevTab]";
}

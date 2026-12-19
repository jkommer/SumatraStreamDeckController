using BarRaider.SdTools;
using SumatraStreamDeckController.State;

namespace SumatraStreamDeckController.Actions;

/// <summary>Two pages side by side with the cover on its own, so double-page spreads line up.</summary>
[PluginActionId("com.jkommer.sumatra.bookview")]
public class BookViewAction(ISDConnection connection, InitialPayload payload) : LayoutKeyAction(connection, payload)
{
    protected override string Command => "[CmdBookView]";
    protected override SumatraLayout Layout => SumatraLayout.Book;
}

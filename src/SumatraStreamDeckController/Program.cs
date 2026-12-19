using System.Runtime.CompilerServices;
using BarRaider.SdTools;
using SumatraStreamDeckController;

[assembly: InternalsVisibleTo("SumatraStreamDeckController.Tests")]

try
{
    // Blocks until Stream Deck disconnects from the plugin.
    SDWrapper.Run(args);
}
finally
{
    SumatraDdeClient.DisposeShared();
}

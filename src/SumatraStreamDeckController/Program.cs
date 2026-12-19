using BarRaider.SdTools;
using SumatraStreamDeckController;

try
{
    // Blocks until Stream Deck disconnects from the plugin.
    SDWrapper.Run(args);
}
finally
{
    SumatraDdeClient.Instance.Dispose();
}

using System.Runtime.CompilerServices;
using BarRaider.SdTools;
using SumatraStreamDeckController;

[assembly: InternalsVisibleTo("SumatraStreamDeckController.Tests")]

try
{
    SDWrapper.Run(args);
}
finally
{
    SumatraDdeClient.DisposeInstance();
}

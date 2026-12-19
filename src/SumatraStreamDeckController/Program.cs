using System.Runtime.CompilerServices;
using BarRaider.SdTools;
using SumatraStreamDeckController.Dde;

[assembly: InternalsVisibleTo("SumatraStreamDeckController.Tests")]

try
{
    SDWrapper.Run(args);
}
finally
{
    SumatraDdeClient.DisposeInstance();
}

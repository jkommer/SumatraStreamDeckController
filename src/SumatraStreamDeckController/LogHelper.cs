using BarRaider.SdTools;

namespace SumatraStreamDeckController;

public static class LogHelper
{
    public static void Log(TracingLevel level, string message)
    {
        try
        {
            Logger.Instance.LogMessage(level, message);
        }
        catch
        {
        }
    }
}

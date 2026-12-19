using BarRaider.SdTools;
using SumatraStreamDeckController.Dde;

namespace SumatraStreamDeckController.Actions;

public static class ConnectionExtensions
{
    extension(ISDConnection connection)
    {
        /// <summary>Shows the alert on the key or dial; logs instead of throwing if that fails.</summary>
        public async Task TryShowAlertAsync(string action)
        {
            try
            {
                await connection.ShowAlert();
            }
            catch (Exception ex)
            {
                LogHelper.Log(TracingLevel.ERROR, $"{action}: showing the alert failed: {ex}");
            }
        }

        /// <summary>
        /// Sends a command to SumatraPDF and shows the alert if there is none to send or SumatraPDF didn't take it.
        /// Never throws: the Stream Deck library doesn't catch exceptions from event handlers.
        /// </summary>
        public async Task SendToSumatraAsync(ISumatraClient client, string? command, string action)
        {
            try
            {
                if (command is null || !await client.ExecuteAsync(command))
                {
                    await connection.TryShowAlertAsync(action);
                }
            }
            catch (Exception ex)
            {
                LogHelper.Log(TracingLevel.ERROR, $"{action}: {ex}");
            }
        }
    }
}

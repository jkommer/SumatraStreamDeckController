using BarRaider.SdTools;
using Newtonsoft.Json.Linq;

namespace SumatraStreamDeckController.Actions;

/// <summary>A key that sends one SumatraPDF command when pressed, and shows the alert if SumatraPDF didn't take it.</summary>
public abstract class SumatraKeyAction : KeypadBase
{
    protected SumatraKeyAction(ISDConnection connection, InitialPayload payload)
        : this(connection, payload, SumatraDdeClient.Instance)
    {
    }

    /// <summary>For tests: as the other constructor, but sending to <paramref name="client"/> instead of the shared <see cref="SumatraDdeClient.Instance"/>.</summary>
    private protected SumatraKeyAction(ISDConnection connection, InitialPayload payload, ISumatraClient client)
        : base(connection, payload)
        => Client = client;

    private protected ISumatraClient Client { get; }

    /// <summary>The DDE command to send, e.g. <c>[CmdGoToNextPage]</c>, read at each press; null if there is nothing valid to send.</summary>
    protected abstract string? Command { get; }

    public override void KeyPressed(KeyPayload payload) => _ = Connection.SendToSumatraAsync(Client, Command, GetType().Name);

    /// <summary>Called when the user changes the key's settings; the constructor gets the saved ones from its payload.</summary>
    protected virtual void OnSettingsChanged(JObject? settings) { }

    public sealed override void ReceivedSettings(ReceivedSettingsPayload payload) => OnSettingsChanged(payload.Settings);

    public override void KeyReleased(KeyPayload payload) { }
    public override void ReceivedGlobalSettings(ReceivedGlobalSettingsPayload payload) { }
    public override void OnTick() { }
    public override void Dispose() { }
}

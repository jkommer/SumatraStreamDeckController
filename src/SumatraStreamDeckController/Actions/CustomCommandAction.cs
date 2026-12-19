using BarRaider.SdTools;
using Newtonsoft.Json.Linq;

namespace SumatraStreamDeckController.Actions;

/// <summary>Sends whatever SumatraPDF command is set in the key's settings, e.g. <c>CmdToggleFullscreen</c>.</summary>
[PluginActionId("com.jkommer.sumatra.customcommand")]
public class CustomCommandAction : SumatraKeyAction
{
    private const string CommandKey = "command";
    private volatile string? _command;

    public CustomCommandAction(ISDConnection connection, InitialPayload payload)
        : this(connection, payload, SumatraDdeClient.Instance)
    {
    }

    /// <summary>For tests: as the other constructor, but sending to <paramref name="client"/> instead of the shared <see cref="SumatraDdeClient.Instance"/>.</summary>
    internal CustomCommandAction(ISDConnection connection, InitialPayload payload, ISumatraClient client)
        : base(connection, payload, client)
        => _command = Normalize(payload.Settings);

    protected override string? Command => _command;

    protected override void OnSettingsChanged(JObject? settings) => _command = Normalize(settings);

    /// <summary>
    /// Returns the setting as a DDE command: <c>CmdFoo</c> becomes <c>[CmdFoo]</c>, and text already in brackets
    /// (one command or several, <c>[CmdA][CmdB]</c>) is sent as it is. Null when the setting is empty.
    /// </summary>
    internal static string? Normalize(JObject? settings)
    {
        var text = settings?[CommandKey]?.Value<string>()?.Trim();
        if (string.IsNullOrEmpty(text))
        {
            return null;
        }

        return text.StartsWith('[') ? text : $"[{text}]";
    }
}

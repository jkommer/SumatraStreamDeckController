using System.Globalization;
using Newtonsoft.Json.Linq;

namespace SumatraStreamDeckController.Actions;

/// <summary>
/// Reads a dial's settings as its property inspector stores them (every value a string). Anything missing, unknown or
/// out of range falls back to the default, so a dial added before a setting existed, or a hand-edited profile, keeps
/// working.
/// </summary>
internal static class DialSettings
{
    /// <summary>Setting for what pressing the dial (or tapping its touch strip) does.</summary>
    public const string PressActionKey = "pressAction";

    /// <summary>The <see cref="PressActionKey"/> value for doing nothing.</summary>
    public const string NoPressAction = "none";

    /// <summary>
    /// The command for the press action in <paramref name="settings"/>: the matching entry of
    /// <paramref name="choices"/>, null for <see cref="NoPressAction"/>, <paramref name="defaultCommand"/> otherwise.
    /// </summary>
    public static string? PressCommand(JObject? settings, IReadOnlyDictionary<string, string> choices, string defaultCommand)
    {
        var value = Text(settings, PressActionKey);
        if (value == NoPressAction)
        {
            return null;
        }

        return value is not null && choices.TryGetValue(value, out var command) ? command : defaultCommand;
    }

    /// <summary>
    /// The whole number in setting <paramref name="key"/> if it lies between 1 and <paramref name="max"/>,
    /// <paramref name="defaultValue"/> otherwise.
    /// </summary>
    public static int Limit(JObject? settings, string key, int defaultValue, int max)
        => int.TryParse(Text(settings, key), NumberStyles.None, CultureInfo.InvariantCulture, out var value) && value >= 1 && value <= max
            ? value
            : defaultValue;

    private static string? Text(JObject? settings, string key)
        => settings?[key] is JValue { Value: not null } value ? value.ToString(CultureInfo.InvariantCulture).Trim() : null;
}

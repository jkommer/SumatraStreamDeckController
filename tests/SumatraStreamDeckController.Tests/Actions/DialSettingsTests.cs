using Newtonsoft.Json.Linq;
using Shouldly;
using SumatraStreamDeckController.Actions;

namespace SumatraStreamDeckController.Tests.Actions;

public class DialSettingsTests
{
    private static readonly Dictionary<string, string> _choices = new()
    {
        ["a"] = "[CmdA]",
        ["b"] = "[CmdB]",
    };

    [Theory]
    [InlineData("a", "[CmdA]")]
    [InlineData("b", "[CmdB]")]
    [InlineData(" b ", "[CmdB]")]
    [InlineData("none", null)]
    [InlineData("unknown", "[Default]")]
    [InlineData("", "[Default]")]
    public void PressCommand_MapsTheChoice(string value, string? expected) => DialSettings
        .PressCommand(new() { ["pressAction"] = value }, _choices, "[Default]")
        .ShouldBe(expected);

    [Fact]
    public void PressCommand_WithoutTheSetting_IsTheDefault()
    {
        DialSettings
            .PressCommand(null, _choices, "[Default]")
            .ShouldBe("[Default]");

        DialSettings
            .PressCommand([], _choices, "[Default]")
            .ShouldBe("[Default]");

        DialSettings
            .PressCommand(new() { ["pressAction"] = null }, _choices, "[Default]")
            .ShouldBe("[Default]");
    }

    [Theory]
    [InlineData("1", 1)]
    [InlineData("7", 7)]
    [InlineData(" 7 ", 7)]
    [InlineData("50", 50)]
    [InlineData("51", 10)]
    [InlineData("0", 10)]
    [InlineData("-3", 10)]
    [InlineData("2.5", 10)]
    [InlineData("abc", 10)]
    [InlineData("", 10)]
    public void Limit_IsTheNumberWhenInRange(string value, int expected)
        => DialSettings
            .Limit(new() { ["max"] = value }, "max", defaultValue: 10, max: 50)
            .ShouldBe(expected);

    [Fact]
    public void Limit_AcceptsANumberStoredAsANumber()
        => DialSettings
            .Limit(new() { ["max"] = 7 }, "max", defaultValue: 10, max: 50)
            .ShouldBe(7);

    [Fact]
    public void Limit_WithoutTheSetting_IsTheDefault()
    {
        DialSettings
            .Limit(null, "max", defaultValue: 10, max: 50)
            .ShouldBe(10);

        DialSettings
            .Limit([], "max", defaultValue: 10, max: 50)
            .ShouldBe(10);
    }
}

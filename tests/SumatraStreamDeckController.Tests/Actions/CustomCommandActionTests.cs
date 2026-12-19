using Newtonsoft.Json.Linq;
using Shouldly;
using SumatraStreamDeckController.Actions;
using SumatraStreamDeckController.Tests.Dde;

namespace SumatraStreamDeckController.Tests.Actions;

public class CustomCommandActionTests
{
    private readonly FakeSdConnection _connection = new();
    private readonly FakeSumatraClient _client = new();

    [Theory]
    [InlineData("CmdToggleFullscreen", "[CmdToggleFullscreen]")]
    [InlineData("  CmdToggleFullscreen  ", "[CmdToggleFullscreen]")]
    [InlineData("[CmdToggleFullscreen]", "[CmdToggleFullscreen]")]
    [InlineData("[CmdA][CmdB]", "[CmdA][CmdB]")]
    [InlineData(" [CmdA] ", "[CmdA]")]
    public void Normalize_PutsTheCommandInBrackets_UnlessItAlreadyIs(string setting, string expected)
    {
        CustomCommandAction
            .Normalize(new() { ["command"] = setting })
            .ShouldBe(expected);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Normalize_ReturnsNull_ForAnEmptySetting(string setting)
    {
        CustomCommandAction
            .Normalize(new() { ["command"] = setting })
            .ShouldBeNull();
    }

    [Fact]
    public void Normalize_ReturnsNull_WithoutTheSetting()
    {
        CustomCommandAction
            .Normalize(null)
            .ShouldBeNull();

        CustomCommandAction
            .Normalize([])
            .ShouldBeNull();

        CustomCommandAction
            .Normalize(new() { ["command"] = JValue.CreateNull() })
            .ShouldBeNull();
    }

    [Fact]
    public void KeyPressed_SendsTheSavedCommand()
    {
        using var action = CreateAction(new() { ["command"] = "CmdToggleFullscreen" });

        action.KeyPressed(null!);

        _client.Executed.ShouldBe(["[CmdToggleFullscreen]"]);
        _connection.Alerts.ShouldBe(0);
    }

    [Fact]
    public void KeyPressed_SendsTheChangedCommand()
    {
        using var action = CreateAction(new() { ["command"] = "CmdA" });

        action.ReceivedSettings(TestPayloads.Settings(new() { ["command"] = "CmdB" }));
        action.KeyPressed(null!);

        _client.Executed.ShouldBe(["[CmdB]"]);
    }

    [Fact]
    public void KeyPressed_WithoutACommand_ShowsTheAlert()
    {
        using var action = CreateAction(new());

        action.KeyPressed(null!);

        _client.Executed.ShouldBeEmpty();
        _connection.Alerts.ShouldBe(1);
    }

    [Fact]
    public void KeyPressed_ShowsTheAlert_WhenSumatraDoesNotTakeTheCommand()
    {
        _client.Accept = false;
        using var action = CreateAction(new() { ["command"] = "CmdNope" });

        action.KeyPressed(null!);

        _connection.Alerts.ShouldBe(1);
    }

    private CustomCommandAction CreateAction(JObject settings) => new(_connection, TestPayloads.Initial(settings), _client);
}

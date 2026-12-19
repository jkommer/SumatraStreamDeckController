using Newtonsoft.Json.Linq;
using Shouldly;
using SumatraStreamDeckController.Actions;
using SumatraStreamDeckController.State;
using SumatraStreamDeckController.Tests.Dde;
using SumatraStreamDeckController.Tests.State;

namespace SumatraStreamDeckController.Tests.Actions;

public class ZoomDialActionTests
{
    private readonly FakeSdConnection _connection = new();
    private readonly FakeSumatraClient _client = new();
    private readonly FakeStateSource _states = new();

    [Theory]
    [InlineData(null, "")]
    [InlineData(SumatraState.ZoomFitPage, "Fit page")]
    [InlineData(SumatraState.ZoomFitWidth, "Fit width")]
    [InlineData(SumatraState.ZoomFitContent, "Fit content")]
    [InlineData(100.0, "100%")]
    [InlineData(12.5, "12.5%")]
    [InlineData(33.333, "33.3%")]
    [InlineData(6400.0, "6400%")]
    [InlineData(0.0, "")]
    [InlineData(-4.0, "")]
    public void Describe_ShowsTheZoom(double? zoom, string expected)
    {
        ZoomDialAction.Describe(zoom).ShouldBe(expected);
    }

    [Fact]
    public void Turning_ZoomsInAndOut()
    {
        using var action = CreateAction();

        action.DialRotate(TestPayloads.Rotate(2));
        action.DialRotate(TestPayloads.Rotate(-1));

        _client.Executed.ShouldBe(["[CmdZoomIn]", "[CmdZoomIn]", "[CmdZoomOut]"]);
    }

    [Fact]
    public void PressingOrTapping_FitsThePage()
    {
        using var action = CreateAction();

        action.DialDown(null!);
        action.TouchPress(null!);

        _client.Executed.ShouldBe(["[CmdZoomFitPage]", "[CmdZoomFitPage]"]);
    }

    [Fact]
    public async Task ShowsTheZoom_AndOnlyWhenItChanged()
    {
        using var action = CreateAction();

        await _states.RaiseAsync(new("vol01", "1", 1, 30, Zoom: 150));
        // A turned page alone doesn't change what the dial shows.
        await _states.RaiseAsync(new("vol01", "2", 2, 30, Zoom: 150));
        await _states.RaiseAsync(new("vol01", "2", 2, 30, Zoom: SumatraState.ZoomFitWidth));

        _connection.Feedback.Select(f => f["value"]).ShouldBe(["150%", "Fit width"]);
        _connection.Feedback.ShouldAllBe(f => f["title"] == "Zoom");
    }

    [Fact]
    public async Task FeedbackThatFailed_IsReportedAndSentAgain()
    {
        using var action = CreateAction();
        _connection.UpdatesToFail = 1;
        var state = new SumatraState("vol01", "1", 1, 30, Zoom: 150);

        (await _states.RaiseAsync(state)).ShouldBe([false]);
        (await _states.RaiseAsync(state)).ShouldBe([true]);

        _connection.Feedback.Select(f => f["value"]).ShouldBe(["150%"]);
    }

    [Theory]
    [InlineData("fitwidth", "[CmdZoomFitWidth]")]
    [InlineData("fitcontent", "[CmdZoomFitContent]")]
    [InlineData("fitpage", "[CmdZoomFitPage]")]
    [InlineData("unknown", "[CmdZoomFitPage]")]
    public void PressAction_FromTheSettings_IsRunOnPressAndTap(string value, string command)
    {
        using var action = CreateAction(new JObject { ["pressAction"] = value });

        action.DialDown(null!);
        action.TouchPress(null!);

        _client.Executed.ShouldBe([command, command]);
    }

    [Fact]
    public void PressActionNothing_SendsNothing_AndShowsNoAlert()
    {
        using var action = CreateAction(new JObject { ["pressAction"] = "none" });

        action.DialDown(null!);
        action.TouchPress(null!);

        _client.Executed.ShouldBeEmpty();
        _connection.Alerts.ShouldBe(0);
    }

    [Fact]
    public void StepLimit_FromTheSettings_CapsAFastSpin_AndCanBeChanged()
    {
        _client.HoldCommands = true;
        using var action = CreateAction(new JObject { ["maxSteps"] = "2" });

        action.DialRotate(TestPayloads.Rotate(10));
        CompleteAll();
        _client.Executed.Count.ShouldBe(2);

        action.ReceivedSettings(TestPayloads.Settings(new JObject { ["maxSteps"] = "6" }));
        action.DialRotate(TestPayloads.Rotate(-10));
        CompleteAll();
        _client.Executed.Count(c => c == ZoomDialAction.ZoomOut).ShouldBe(6);
    }

    private void CompleteAll()
    {
        while (_client.InFlight > 0)
        {
            _client.Complete();
        }
    }

    private ZoomDialAction CreateAction(JObject? settings = null) => new(_connection, TestPayloads.Initial(settings), _client, _states);
}

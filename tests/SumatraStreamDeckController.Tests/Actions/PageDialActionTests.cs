using Newtonsoft.Json.Linq;
using Shouldly;
using SumatraStreamDeckController.Actions;
using SumatraStreamDeckController.State;
using SumatraStreamDeckController.Tests.Dde;
using SumatraStreamDeckController.Tests.State;

namespace SumatraStreamDeckController.Tests.Actions;

public class PageDialActionTests
{
    private readonly FakeSdConnection _connection = new();
    private readonly FakeSumatraClient _client = new();
    private readonly FakeStateSource _states = new();

    [Fact]
    public void Turning_TurnsPages()
    {
        using var action = CreateAction();

        action.DialRotate(TestPayloads.Rotate(2));
        action.DialRotate(TestPayloads.Rotate(-1));

        _client.Executed.ShouldBe([PageDialAction.NextPage, PageDialAction.NextPage, PageDialAction.PreviousPage]);
    }

    [Fact]
    public void PressingWithoutTurning_TogglesFullscreenOnRelease()
    {
        using var action = CreateAction();

        action.DialDown(null!);
        _client.Executed.ShouldBeEmpty();

        action.DialUp(null!);
        _client.Executed.ShouldBe([PageDialAction.DefaultPressCommand]);
    }

    [Fact]
    public void TurningWhilePressed_SwitchesFiles_AndDoesNotToggleFullscreen()
    {
        using var action = CreateAction();

        action.DialDown(null!);
        action.DialRotate(TestPayloads.Rotate(1, pressed: true));
        action.DialRotate(TestPayloads.Rotate(-1, pressed: true));
        action.DialUp(null!);

        _client.Executed.ShouldBe([PageDialAction.NextFile, PageDialAction.PreviousFile]);
    }

    [Fact]
    public void APressAfterAPressAndTurn_TogglesFullscreenAgain()
    {
        using var action = CreateAction();
        action.DialDown(null!);
        action.DialRotate(TestPayloads.Rotate(1, pressed: true));
        action.DialUp(null!);

        action.DialDown(null!);
        action.DialUp(null!);

        _client.Executed.ShouldBe([PageDialAction.NextFile, PageDialAction.DefaultPressCommand]);
    }

    [Fact]
    public void TurningWhilePressed_DropsThePagesStillPending()
    {
        _client.HoldCommands = true;
        using var action = CreateAction();

        // One page in flight, four waiting.
        action.DialRotate(TestPayloads.Rotate(5));
        action.DialDown(null!);
        action.DialRotate(TestPayloads.Rotate(1, pressed: true));
        while (_client.InFlight > 0)
        {
            _client.Complete();
        }

        _client.Executed.ShouldBe([PageDialAction.NextPage, PageDialAction.NextFile]);
    }

    [Fact]
    public void TouchPress_TogglesFullscreen()
    {
        using var action = CreateAction();

        action.TouchPress(null!);

        _client.Executed.ShouldBe([PageDialAction.DefaultPressCommand]);
    }

    [Fact]
    public void ACommandSumatraDoesNotTake_ShowsTheAlert()
    {
        _client.Accept = false;
        using var action = CreateAction();

        action.DialRotate(TestPayloads.Rotate(1));
        action.TouchPress(null!);

        _connection.Alerts.ShouldBe(2);
    }

    [Fact]
    public async Task ShowsTheFileThePageAndTheProgress()
    {
        using var action = CreateAction();

        (await _states.RaiseAsync(new("vol01", "6", 6, 30))).ShouldBe([true]);

        _connection.Feedback.Single().ShouldBe(new()
        {
            ["title"] = "vol01",
            ["value"] = "6 / 30",
            ["indicator"] = "20",
        });
    }

    [Theory]
    [InlineData("a very long file name indeed", "a very long file …")]
    [InlineData("exactly 18 chars..", "exactly 18 chars..")]
    public void CreateFeedback_ShortensLongFileNames(string fileName, string title)
    {
        PageDialAction
            .CreateFeedback(new(fileName, "1", 1, 3)).Title
            .ShouldBe(title);
    }

    [Fact]
    public void CreateFeedback_WithoutADocument_ShowsSumatraPdf()
    {
        PageDialAction.CreateFeedback(SumatraState.None).ShouldBe(("SumatraPDF", "", "0"));
    }

    [Fact]
    public void CreateFeedback_WithoutAPageCount_ShowsThePageOnly()
    {
        PageDialAction
            .CreateFeedback(new("doc", "iv", 0, 0))
            .ShouldBe(("doc", "iv", "0"));
    }

    [Fact]
    public void CreateFeedback_RoundsTheProgress()
    {
        PageDialAction
            .CreateFeedback(new("doc", "1", 1, 3)).Indicator
            .ShouldBe("33.33");
    }

    [Fact]
    public async Task UnchangedFeedback_IsNotSentAgain()
    {
        using var action = CreateAction();

        await _states.RaiseAsync(new("vol01", "6", 6, 30, Zoom: 100));
        await _states.RaiseAsync(new("vol01", "6", 6, 30, Zoom: 150));

        _connection.Feedback.Count.ShouldBe(1);
    }

    [Fact]
    public async Task FeedbackThatFailed_IsReportedAndSentAgain()
    {
        using var action = CreateAction();
        _connection.UpdatesToFail = 1;
        var state = new SumatraState("vol01", "6", 6, 30);

        (await _states.RaiseAsync(state)).ShouldBe([false]);
        _connection.Feedback.ShouldBeEmpty();

        (await _states.RaiseAsync(state)).ShouldBe([true]);
        _connection.Feedback.Count.ShouldBe(1);
    }

    [Fact]
    public void Dispose_Unsubscribes()
    {
        var action = CreateAction();
        _states.Subscribers.ShouldBe(1);

        action.Dispose();

        _states.Subscribers.ShouldBe(0);
    }

    [Fact]
    public void PressAction_FromTheSettings_IsRunOnPressAndTap()
    {
        using var action = CreateAction(new() { ["pressAction"] = "presentation" });

        action.DialDown(null!);
        action.DialUp(null!);
        action.TouchPress(null!);

        _client.Executed.ShouldBe(["[CmdTogglePresentationMode]", "[CmdTogglePresentationMode]"]);
    }

    [Fact]
    public void PressActionNothing_SendsNothing_AndShowsNoAlert()
    {
        using var action = CreateAction(new() { ["pressAction"] = "none" });

        action.DialDown(null!);
        action.DialUp(null!);
        action.TouchPress(null!);

        _client.Executed.ShouldBeEmpty();
        _connection.Alerts.ShouldBe(0);
    }

    [Fact]
    public void PressAction_ChangedInTheSettings_AppliesAtOnce()
    {
        using var action = CreateAction();

        action.ReceivedSettings(TestPayloads.Settings(new() { ["pressAction"] = "firstpage" }));
        action.TouchPress(null!);

        _client.Executed.ShouldBe(["[CmdGoToFirstPage]"]);
    }

    [Fact]
    public void PageAndFileLimits_FromTheSettings_CapAFastSpin()
    {
        _client.HoldCommands = true;
        using var action = CreateAction(new() { ["maxPages"] = "3", ["maxFiles"] = "1" });

        action.DialRotate(TestPayloads.Rotate(20));
        CompleteAll();
        action.DialRotate(TestPayloads.Rotate(5, pressed: true));
        CompleteAll();

        _client.Executed.Count(c => c == PageDialAction.NextPage).ShouldBe(3);
        _client.Executed.Count(c => c == PageDialAction.NextFile).ShouldBe(1);
    }

    [Fact]
    public void PageLimit_ChangedInTheSettings_AppliesToTheNextTurn()
    {
        _client.HoldCommands = true;
        using var action = CreateAction();

        action.ReceivedSettings(TestPayloads.Settings(new() { ["maxPages"] = "4" }));
        action.DialRotate(TestPayloads.Rotate(20));
        CompleteAll();

        _client.Executed.Count.ShouldBe(4);
    }

    [Fact]
    public void Limits_Default_ToTenPagesAndTwoFiles()
    {
        _client.HoldCommands = true;
        using var action = CreateAction(new() { ["maxPages"] = "999", ["maxFiles"] = "" });

        action.DialRotate(TestPayloads.Rotate(50));
        CompleteAll();
        action.DialRotate(TestPayloads.Rotate(50, pressed: true));
        CompleteAll();

        _client.Executed.Count(c => c == PageDialAction.NextPage).ShouldBe(PageDialAction.DefaultMaxPages);
        _client.Executed.Count(c => c == PageDialAction.NextFile).ShouldBe(PageDialAction.DefaultMaxFiles);
    }

    private void CompleteAll()
    {
        while (_client.InFlight > 0)
        {
            _client.Complete();
        }
    }

    private PageDialAction CreateAction(JObject? settings = null) => new(_connection, TestPayloads.Initial(settings), _client, _states);
}

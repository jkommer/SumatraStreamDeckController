using Shouldly;
using SumatraStreamDeckController.Actions;
using SumatraStreamDeckController.Tests.Dde;

namespace SumatraStreamDeckController.Tests.Actions;

public class TickPumpTests
{
    private const string Forward = "[Forward]";
    private const string Backward = "[Backward]";

    private readonly FakeSumatraClient _client = new() { HoldCommands = true };
    private int _failures;

    [Fact]
    public void Add_SendsOneCommandAtATime()
    {
        var pump = CreatePump(maxPending: 10);

        pump.Add(3);

        _client.Executed.ShouldBe([Forward]);
        _client.InFlight.ShouldBe(1);

        _client.Complete();
        _client.Executed.ShouldBe([Forward, Forward]);
        _client.InFlight.ShouldBe(1);

        _client.Complete();
        _client.Complete();
        _client.Executed.ShouldBe([Forward, Forward, Forward]);
        _client.InFlight.ShouldBe(0);
    }

    [Fact]
    public void Add_WhileACommandIsInFlight_OnlyAddsToThePendingSteps()
    {
        var pump = CreatePump(maxPending: 10);

        pump.Add(1);
        pump.Add(1);
        pump.Add(1);

        _client.InFlight.ShouldBe(1);
        CompleteAll();
        _client.Executed.ShouldBe([Forward, Forward, Forward]);
    }

    [Fact]
    public void Add_SendsBackwardForNegativeTicks()
    {
        var pump = CreatePump(maxPending: 10);

        pump.Add(-2);
        CompleteAll();

        _client.Executed.ShouldBe([Backward, Backward]);
    }

    [Fact]
    public void Add_CapsThePendingSteps()
    {
        var pump = CreatePump(maxPending: 2);

        // The big turn is capped at two steps, one of which is sent at once; the later ticks only fill the pending
        // steps up to the cap again.
        pump.Add(10);
        pump.Add(5);
        pump.Add(1);
        CompleteAll();

        _client.Executed.ShouldBe([Forward, Forward, Forward]);
    }

    [Fact]
    public void Add_CapsThePendingStepsBackwardToo()
    {
        var pump = CreatePump(maxPending: 2);

        pump.Add(-10);
        CompleteAll();

        _client.Executed.ShouldBe([Backward, Backward]);
    }

    [Fact]
    public void TurningBack_CancelsPendingSteps()
    {
        var pump = CreatePump(maxPending: 10);

        pump.Add(4);    // one sent, three pending
        pump.Add(-2);   // one pending
        CompleteAll();

        _client.Executed.ShouldBe([Forward, Forward]);
    }

    [Fact]
    public void TurningBackFurther_ReversesOnceThePendingStepsAreCancelled()
    {
        var pump = CreatePump(maxPending: 10);

        pump.Add(2);    // one sent, one pending
        pump.Add(-3);   // two pending backward
        CompleteAll();

        _client.Executed.ShouldBe([Forward, Backward, Backward]);
    }

    [Fact]
    public void Clear_DropsThePendingSteps()
    {
        var pump = CreatePump(maxPending: 10);

        pump.Add(5);
        pump.Clear();
        CompleteAll();

        _client.Executed.ShouldBe([Forward]);
    }

    [Fact]
    public void AFailedCommand_DropsThePendingSteps_AndCallsOnFailure()
    {
        var pump = CreatePump(maxPending: 10);

        pump.Add(5);
        _client.Complete(accepted: false);

        _failures.ShouldBe(1);
        _client.Executed.ShouldBe([Forward]);
        _client.InFlight.ShouldBe(0);
    }

    [Fact]
    public void AfterAFailure_TheNextTurnSendsAgain()
    {
        var pump = CreatePump(maxPending: 10);
        pump.Add(5);
        _client.Complete(accepted: false);

        pump.Add(-1);
        CompleteAll();

        _client.Executed.ShouldBe([Forward, Backward]);
        _failures.ShouldBe(1);
    }

    [Fact]
    public void AddingNothing_SendsNothing()
    {
        var pump = CreatePump(maxPending: 10);

        pump.Add(0);

        _client.Executed.ShouldBeEmpty();
    }

    [Fact]
    public void MaxPending_CanBeRaisedWhileInUse()
    {
        var pump = CreatePump(maxPending: 2);
        pump.MaxPending = 5;

        pump.Add(9);
        CompleteAll();

        // Capped at five steps (one of them sent at once), not the two it was created with.
        _client.Executed.Count.ShouldBe(5);
    }

    [Fact]
    public void MaxPending_LoweredBelowWhatIsWaiting_TrimsOnTheNextTick()
    {
        var pump = CreatePump(maxPending: 10);
        pump.Add(8);

        pump.MaxPending = 2;
        pump.Add(1);
        CompleteAll();

        // One sent at once; the seven still waiting, plus the new tick, are trimmed to two.
        _client.Executed.Count.ShouldBe(3);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-3)]
    public void MaxPending_IsAtLeastOne(int value)
    {
        var pump = CreatePump(maxPending: value);
        pump.MaxPending.ShouldBe(1);

        pump.MaxPending = value;
        pump.MaxPending.ShouldBe(1);
    }

    private TickPump CreatePump(int maxPending) => new(_client, Forward, Backward, maxPending, () =>
    {
        _failures++;
        return Task.CompletedTask;
    });

    private void CompleteAll()
    {
        while (_client.InFlight > 0)
        {
            _client.Complete();
        }
    }
}

using Shouldly;

namespace SumatraStreamDeckController.Tests;

/// <summary>
/// The DDE client's queueing, deadline and reconnect logic, over a fake transport: no DDE, no SumatraPDF. The
/// deadlines run on a <see cref="FakeTimeProvider"/>, so a test lets one pass with <see cref="FakeTimeProvider.Tick"/>.
/// </summary>
public sealed class SumatraDdeClientTests : IAsyncDisposable
{
    private const uint StaleConversation = 0x400A;
    private static readonly IntPtr _frame = 100;

    private readonly FakeDdeTransport _dde = new();
    private readonly FakeSumatraWindows _windows = new();
    private readonly FakeTimeProvider _time = new();
    private readonly List<Gate> _gates = [];
    private readonly SumatraDdeClient _client;
    private int _commandsExecuted;

    public SumatraDdeClientTests()
    {
        _windows.SetFrames(_frame);
        _dde.Partner = _frame;

        // CommandExecuted is raised on the DDE thread before it takes the next item, so once a later item is done
        // (see Drain), every event for the items before it has been raised.
        _client = new(_dde, _windows, _time, raise => raise());
        _client.CommandExecuted += () => Interlocked.Increment(ref _commandsExecuted);
    }

    public async ValueTask DisposeAsync()
    {
        foreach (var gate in _gates)
        {
            gate.Open();
        }

        _client.Dispose();
        await _client.Stopped.WaitAsync(TaskTestExtensions.DefaultTimeout);
    }

    [Fact]
    public async Task Execute_SendsTheCommand_AndRaisesCommandExecuted()
    {
        (await _client.ExecuteAsync("[A]").WithTimeout()).ShouldBeTrue();
        await Drain();

        _dde.Calls.ShouldBe(["Initialize", "Connect", "Execute [A]", "Request [Drain]"]);
        _commandsExecuted.ShouldBe(1);
    }

    [Fact]
    public async Task Request_ReturnsTheReply_AndRaisesNoCommandExecuted()
    {
        (await _client.RequestAsync("[GetFileState]").WithTimeout()).ShouldBe("reply");
        await Drain();

        _commandsExecuted.ShouldBe(0);
    }

    [Fact]
    public async Task KeepsTheConversation_BetweenTransactions()
    {
        (await _client.ExecuteAsync("[A]").WithTimeout()).ShouldBeTrue();
        (await _client.ExecuteAsync("[B]").WithTimeout()).ShouldBeTrue();

        _dde.Calls.Count(call => call == "Connect").ShouldBe(1);
    }

    [Fact]
    public async Task EveryDdeCall_IsMadeOnTheOneDdeThread()
    {
        await _client.ExecuteAsync("[A]").WithTimeout();
        await Drain();
        _client.Dispose();
        await _client.Stopped.WithTimeout();

        _dde.Calls[^1].ShouldBe("Uninitialize");
        _dde.Threads.Count.ShouldBe(1);
        _dde.Threads.ShouldNotContain(Environment.CurrentManagedThreadId);
    }

    [Fact]
    public async Task DeadlinePassingDuringASlowConnect_GivesUpWithoutSendingTheCommand()
    {
        var connecting = HoldConnect();
        var pressed = _client.ExecuteAsync("[A]");
        await connecting.Entered.WithTimeout();

        _time.Tick();

        // The caller has its answer while the DDE thread is still stuck in the connect.
        (await pressed.WithTimeout()).ShouldBeFalse();

        connecting.Open();
        await Drain();

        _dde.Calls.ShouldBe(["Initialize", "Connect", "Request [Drain]"]);
        _commandsExecuted.ShouldBe(0);
    }

    [Fact]
    public async Task RequestWhoseDeadlinePassesDuringASlowConnect_ReturnsNull_AndIsNotSent()
    {
        var connecting = HoldConnect();
        var request = _client.RequestAsync("[GetFileState]");
        await connecting.Entered.WithTimeout();

        _time.Tick();
        (await request.WithTimeout()).ShouldBeNull();

        connecting.Open();
        await Drain();

        _dde.Calls.ShouldNotContain("Request [GetFileState]");
    }

    [Fact]
    public async Task CommandQueuedPastItsDeadline_IsDropped_WhileTheOneAlreadySentStillCounts()
    {
        var executing = new Gate();
        _gates.Add(executing);
        _dde.OnExecute = command =>
        {
            if (command == "[A]")
            {
                executing.Wait();
            }

            return 0;
        };

        var first = _client.ExecuteAsync("[A]");
        await executing.Entered.WithTimeout();
        var second = _client.ExecuteAsync("[B]");

        _time.Tick();
        (await first.WithTimeout()).ShouldBeFalse();
        (await second.WithTimeout()).ShouldBeFalse();

        // [A] was already sent when its deadline passed, and SumatraPDF accepts it afterwards: the caller has seen
        // the failure, but the displays are refreshed, as it did run. [B] is never sent.
        executing.Open();
        await Drain();

        _dde.Calls.ShouldBe(["Initialize", "Connect", "Execute [A]", "Request [Drain]"]);
        _commandsExecuted.ShouldBe(1);
    }

    [Fact]
    public async Task DeadlinePassingBeforeTheRetryOnANewConversation_GivesUpWithoutReconnecting()
    {
        var executing = new Gate();
        _gates.Add(executing);
        _dde.OnExecute = _ =>
        {
            executing.Wait();
            return StaleConversation;
        };

        var pressed = _client.ExecuteAsync("[A]");
        await executing.Entered.WithTimeout();
        _time.Tick();
        (await pressed.WithTimeout()).ShouldBeFalse();

        // Nothing else is queued, so any Connect after the Disconnect could only be [A]'s retry.
        executing.Open();
        _client.Dispose();
        await _client.Stopped.WithTimeout();

        _dde.Calls.ShouldBe(["Initialize", "Connect", "Execute [A]", "Disconnect", "Uninitialize"]);
        _commandsExecuted.ShouldBe(0);
    }

    [Fact]
    public async Task DeadlinePassingDuringTheReconnect_GivesUpWithoutRetrying()
    {
        var firstTry = true;
        _dde.OnExecute = _ =>
        {
            var stale = firstTry;
            firstTry = false;
            return stale ? StaleConversation : 0;
        };

        var reconnecting = new Gate();
        _gates.Add(reconnecting);
        var connects = 0;
        _dde.OnConnect = () =>
        {
            if (++connects == 2)
            {
                reconnecting.Wait();
            }

            return true;
        };

        var pressed = _client.ExecuteAsync("[A]");
        await reconnecting.Entered.WithTimeout();
        _time.Tick();
        (await pressed.WithTimeout()).ShouldBeFalse();

        reconnecting.Open();
        await Drain();

        _dde.Calls.ShouldBe(["Initialize", "Connect", "Execute [A]", "Disconnect", "Connect", "Request [Drain]"]);
        _commandsExecuted.ShouldBe(0);
    }

    [Fact]
    public async Task StaleConversation_IsReopenedOnce_AndTheCommandRetried()
    {
        var firstTry = true;
        _dde.OnExecute = _ =>
        {
            var stale = firstTry;
            firstTry = false;
            return stale ? StaleConversation : 0;
        };

        (await _client.ExecuteAsync("[A]").WithTimeout()).ShouldBeTrue();
        await Drain();

        _dde.Calls.ShouldBe(["Initialize", "Connect", "Execute [A]", "Disconnect", "Connect", "Execute [A]", "Request [Drain]"]);
        _commandsExecuted.ShouldBe(1);
    }

    [Fact]
    public async Task FailingAgainOnTheNewConversation_GivesUpAfterOneRetry()
    {
        _dde.OnExecute = _ => StaleConversation;

        (await _client.ExecuteAsync("[A]").WithTimeout()).ShouldBeFalse();
        await Drain();

        _dde.Calls.Count(call => call == "Execute [A]").ShouldBe(2);
        _commandsExecuted.ShouldBe(0);
    }

    [Theory]
    [InlineData(DdeError.ExecAckTimeout)]
    [InlineData(DdeError.NotProcessed)]
    public async Task CommandThatTimedOutOrWasRejected_IsNotRetried_AndTheConversationKept(uint error)
    {
        _dde.OnExecute = _ => error;

        (await _client.ExecuteAsync("[A]").WithTimeout()).ShouldBeFalse();
        await Drain();

        _dde.Calls.ShouldBe(["Initialize", "Connect", "Execute [A]", "Request [Drain]"]);
        _commandsExecuted.ShouldBe(0);
    }

    [Fact]
    public async Task UnansweredRequest_IsNotRetried_AndTheNextTransactionReconnects()
    {
        _dde.OnRequest = item => item == "[GetFileState]" ? (null, DdeError.DataAckTimeout) : ("reply", 0);

        (await _client.RequestAsync("[GetFileState]").WithTimeout()).ShouldBeNull();
        (await _client.ExecuteAsync("[A]").WithTimeout()).ShouldBeTrue();

        _dde.Calls.ShouldBe(["Initialize", "Connect", "Request [GetFileState]", "Disconnect", "Connect", "Execute [A]"]);
    }

    [Fact]
    public async Task WithoutASumatraPdfWindow_DoesNotConnect()
    {
        _windows.SetFrames();

        (await _client.ExecuteAsync("[A]").WithTimeout()).ShouldBeFalse();

        _dde.Calls.ShouldBe(["Initialize"]);
    }

    [Fact]
    public async Task WhileEverySumatraPdfWindowIsHung_DoesNotConnect()
    {
        _windows.SetHung(_frame);

        (await _client.ExecuteAsync("[A]").WithTimeout()).ShouldBeFalse();

        _dde.Calls.ShouldBe(["Initialize"]);
    }

    [Fact]
    public async Task FailedConnect_FailsTheTransaction_AndTheNextOneTriesAgain()
    {
        _dde.OnConnect = () => false;
        (await _client.ExecuteAsync("[A]").WithTimeout()).ShouldBeFalse();

        _dde.OnConnect = () => true;
        (await _client.ExecuteAsync("[B]").WithTimeout()).ShouldBeTrue();

        _dde.Calls.ShouldBe(["Initialize", "Connect", "Connect", "Execute [B]"]);
    }

    [Fact]
    public async Task ConnectedWindow_IsTheFrameOfTheConversationsPartner()
    {
        IntPtr helper = 7;
        _windows.SetHelper(helper, _frame);
        _dde.Partner = helper;

        await _client.ExecuteAsync("[A]").WithTimeout();

        _client.ConnectedWindow.ShouldBe(_frame);
    }

    [Fact]
    public async Task ConnectedWindow_IsKeptAfterTheConversationClosed()
    {
        _dde.OnRequest = _ => (null, DdeError.DataAckTimeout);

        await _client.RequestAsync("[GetFileState]").WithTimeout();

        _dde.Calls[^1].ShouldBe("Disconnect");
        _client.ConnectedWindow.ShouldBe(_frame);
    }

    [Fact]
    public async Task ConnectedWindow_IsZero_WhenTheNewConversationsPartnerCantBeTold()
    {
        _dde.OnRequest = _ => (null, DdeError.DataAckTimeout);
        await _client.RequestAsync("[GetFileState]").WithTimeout();
        _client.ConnectedWindow.ShouldBe(_frame);

        _dde.Partner = IntPtr.Zero;
        await _client.ExecuteAsync("[A]").WithTimeout();

        _client.ConnectedWindow.ShouldBe(IntPtr.Zero);
    }

    [Fact]
    public async Task WhenDdeCantBeSetUp_EveryTransactionFails()
    {
        var client = new SumatraDdeClient(new FakeDdeTransport { InitializeError = 0x4006 }, _windows, _time,
            raise => raise());
        try
        {
            (await client.ExecuteAsync("[A]").WithTimeout()).ShouldBeFalse();
            (await client.RequestAsync("[B]").WithTimeout()).ShouldBeNull();
        }
        finally
        {
            client.Dispose();
            await client.Stopped.WithTimeout();
        }
    }

    [Fact]
    public async Task AfterDispose_TransactionsFailAtOnce()
    {
        _client.Dispose();

        (await _client.ExecuteAsync("[A]").WithTimeout()).ShouldBeFalse();
        await _client.Stopped.WithTimeout();
    }

    /// <summary>Makes the next connect block until the returned gate is opened.</summary>
    private Gate HoldConnect()
    {
        var gate = new Gate();
        _gates.Add(gate);
        _dde.OnConnect = () =>
        {
            gate.Wait();
            return true;
        };
        return gate;
    }

    /// <summary>Waits until the DDE thread has worked through everything queued so far.</summary>
    private async Task Drain() => (await _client.RequestAsync("[Drain]").WithTimeout()).ShouldNotBeNull();
}

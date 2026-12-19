using Shouldly;
using SumatraStreamDeckController.State;
using SumatraStreamDeckController.Tests.Dde;

namespace SumatraStreamDeckController.Tests.State;

public class SumatraStatePollerTests
{
    private static readonly SumatraState _page1 = new("vol01", "1", 1, 30);
    private static readonly SumatraState _page2 = new("vol01", "2", 2, 30);

    private readonly FakeStateReader _reader = new();
    private readonly FakeSumatraClient _client = new();
    private readonly FakeTimeProvider _time = new();
    private readonly SumatraStatePoller _poller;

    public SumatraStatePollerTests() => _poller = new(_reader, _client, _time);

    [Fact]
    public void Subscribe_ShowsTheLatestKnownStateAtOnce()
    {
        using var first = Subscribe(out _);
        _reader.State = _page1;
        _time.Tick();

        using var second = Subscribe(out var secondShown);

        secondShown.ShouldBe([_page1]);
    }

    [Fact]
    public void Subscribe_ShowsNone_BeforeAnythingWasRead()
    {
        using var subscription = Subscribe(out var shown);

        shown.ShouldBe([SumatraState.None]);
    }

    [Fact]
    public void Polls_OnlyWhileSomethingIsSubscribed()
    {
        _time.ActiveTimers.ShouldBe(0);

        var first = Subscribe(out _);
        var second = Subscribe(out _);
        _time.ActiveTimers.ShouldBe(1);

        first.Dispose();
        _time.ActiveTimers.ShouldBe(1);

        second.Dispose();
        _time.ActiveTimers.ShouldBe(0);
    }

    [Fact]
    public void AfterTheLastSubscriberLeft_NeitherCommandsNorRefreshRead()
    {
        Subscribe(out _).Dispose();

        _client.RaiseCommandExecuted();
        _poller.Refresh();

        _reader.Reads.ShouldBe(0);
    }

    [Fact]
    public void AfterTheLastSubscriberLeft_TheNextOneStartsFromNone()
    {
        using (Subscribe(out _))
        {
            _reader.State = _page1;
            _time.Tick();
        }

        using var subscription = Subscribe(out var shown);

        shown.ShouldBe([SumatraState.None]);
    }

    [Fact]
    public void ShowsAState_OnlyWhenItChanged()
    {
        using var subscription = Subscribe(out var shown);

        _reader.State = _page1;
        _time.Tick();
        _time.Tick();

        _reader.State = _page2;
        _time.Tick();
        _time.Tick();

        shown.ShouldBe([SumatraState.None, _page1, _page2]);
        _reader.Reads.ShouldBe(4);
    }

    [Fact]
    public void ReadsAfterEachCommand()
    {
        using var subscription = Subscribe(out var shown);

        _reader.State = _page2;
        _client.RaiseCommandExecuted();

        _reader.Reads.ShouldBe(1);
        shown.ShouldBe([SumatraState.None, _page2]);
    }

    [Fact]
    public void ARefreshDuringARead_ReadsOnceMoreAfterIt()
    {
        using var subscription = Subscribe(out var shown);
        _reader.HoldReads = true;

        _time.Tick();
        _client.RaiseCommandExecuted();
        _client.RaiseCommandExecuted();

        // One read at a time, and the refreshes asked for meanwhile make one more read, not two.
        _reader.Running.ShouldBe(1);
        _reader.Complete(_page1);
        _reader.Running.ShouldBe(1);
        _reader.Complete(_page2);

        _reader.Running.ShouldBe(0);
        _reader.Reads.ShouldBe(2);
        shown.ShouldBe([SumatraState.None, _page1, _page2]);
    }

    [Fact]
    public void ARefreshRightAfterARead_StartsANewRead()
    {
        using var subscription = Subscribe(out var shown);
        _reader.HoldReads = true;
        _time.Tick();
        _reader.Complete(_page1);

        _client.RaiseCommandExecuted();

        _reader.Running.ShouldBe(1);
        _reader.Complete(_page2);
        shown.ShouldBe([SumatraState.None, _page1, _page2]);
    }

    [Fact]
    public void AReadThatFails_DoesNotStopThePolling()
    {
        var failing = new ThrowingReader();
        var poller = new SumatraStatePoller(failing, _client, _time);
        using var other = poller.Subscribe(_ => Task.FromResult(true));

        _time.Tick();
        _time.Tick();

        failing.Reads.ShouldBe(2);
    }

    [Fact]
    public void AStateThatFailedToShow_IsShownAgainOnTheNextPoll()
    {
        var results = new Queue<bool>([true, false, true]);
        var shown = new List<SumatraState>();

        using var subscription = _poller.Subscribe(state =>
        {
            shown.Add(state);
            return Task.FromResult(results.Count <= 0 || results.Dequeue());
        });

        _reader.State = _page1;
        _time.Tick();   // fails
        _time.Tick();   // unchanged, but shown again
        _time.Tick();   // unchanged and shown: not again

        shown.ShouldBe([SumatraState.None, _page1, _page1]);
    }

    [Fact]
    public void AStateThatFailedToShow_IsOnlyShownAgainToThatSubscriber()
    {
        var failOnce = true;
        var failingShown = new List<SumatraState>();

        using var failing = _poller.Subscribe(state =>
        {
            failingShown.Add(state);
            var result = !(failOnce && state == _page1);
            failOnce &= result;
            return Task.FromResult(result);
        });

        using var other = Subscribe(out var otherShown);

        _reader.State = _page1;
        _time.Tick();
        _time.Tick();

        failingShown.ShouldBe([SumatraState.None, _page1, _page1]);
        otherShown.ShouldBe([SumatraState.None, _page1]);
    }

    [Fact]
    public void ASubscriberThatThrows_IsShownTheStateAgainOnTheNextPoll()
    {
        var calls = 0;

        using var subscription = _poller.Subscribe(state =>
        {
            calls++;
            return calls == 2 ? throw new InvalidOperationException("test") : Task.FromResult(true);
        });

        _reader.State = _page1;
        _time.Tick();
        _time.Tick();

        calls.ShouldBe(3);
    }

    [Fact]
    public void AStateStillBeingShown_IsNotHandedOverAgain()
    {
        var showing = new TaskCompletionSource<bool>();
        var calls = 0;

        using var subscription = _poller.Subscribe(state =>
        {
            calls++;
            return state == _page1 ? showing.Task : Task.FromResult(true);
        });

        _reader.State = _page1;
        _time.Tick();
        _time.Tick();
        calls.ShouldBe(2);

        // Once it turns out to have failed, it is handed over again.
        showing.SetResult(false);
        _time.Tick();
        calls.ShouldBe(3);
    }

    private IDisposable Subscribe(out List<SumatraState> shown)
    {
        var list = new List<SumatraState>();
        shown = list;

        return _poller.Subscribe(state =>
        {
            list.Add(state);
            return Task.FromResult(true);
        });
    }

    private sealed class ThrowingReader : ISumatraStateReader
    {
        public int Reads { get; private set; }

        public Task<SumatraState> ReadAsync()
        {
            Reads++;
            throw new InvalidOperationException("test");
        }
    }
}

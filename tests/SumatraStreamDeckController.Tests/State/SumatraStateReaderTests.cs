using Shouldly;
using SumatraStreamDeckController.State;
using SumatraStreamDeckController.Tests.Dde;

namespace SumatraStreamDeckController.Tests.State;

/// <summary>Which SumatraPDF window the state reader asks or reads, and how often it asks one that didn't answer.</summary>
public class SumatraStateReaderTests
{
    private const string FileState = "path:C:\\Comics\\vol02.cbz\npage:7\npageCount:40";

    private static readonly IntPtr _front = 100;
    private static readonly IntPtr _back = 200;
    private static readonly SumatraState _frontState = new("front", "1", 1, 10);
    private static readonly SumatraState _backState = new("back", "2", 2, 20);

    private readonly FakeSumatraClient _client = new();
    private readonly FakeSumatraWindows _windows = new();
    private readonly FakeTimeProvider _time = new();
    private readonly SumatraStateReader _reader;

    public SumatraStateReaderTests()
    {
        _windows.SetFrames(_front, _back);
        _windows.SetState(_front, _frontState);
        _windows.SetState(_back, _backState);
        _reader = new(_client, _windows, _time);
    }

    [Fact]
    public async Task WithoutASumatraPdfWindow_ReturnsNone_WithoutAsking()
    {
        _windows.SetFrames();

        (await _reader.ReadAsync().WithTimeout()).ShouldBe(SumatraState.None);

        _client.Requests.ShouldBe(0);
        _windows.ReadWindows.ShouldBeEmpty();
    }

    [Fact]
    public async Task AnsweredRequest_IsTheState()
    {
        _client.Reply = FileState;

        (await _reader.ReadAsync().WithTimeout()).ShouldBe(new SumatraState("vol02", "7", 7, 40));

        _windows.ReadWindows.ShouldBeEmpty();
    }

    [Fact]
    public async Task UnansweredRequest_ReadsTheTopmostWindow_WithoutAConversation()
    {
        (await _reader.ReadAsync().WithTimeout()).ShouldBe(_frontState);

        _windows.ReadWindows.ShouldBe([_front]);
    }

    [Fact]
    public async Task ReadsTheConnectedWindow_RatherThanTheTopmostOne()
    {
        _client.ConnectedWindow = _back;

        (await _reader.ReadAsync().WithTimeout()).ShouldBe(_backState);
    }

    [Fact]
    public async Task ReadsTheTopmostWindow_OnceTheConnectedOneIsClosed()
    {
        _client.ConnectedWindow = _back;
        _windows.SetFrames(_front);

        (await _reader.ReadAsync().WithTimeout()).ShouldBe(_frontState);
    }

    [Fact]
    public async Task WindowThatDidntAnswer_IsAskedAgainOnlyAfter15Seconds()
    {
        _client.ConnectedWindow = _front;
        await _reader.ReadAsync().WithTimeout();
        _client.Requests.ShouldBe(1);

        _time.Advance(TimeSpan.FromSeconds(14));
        (await _reader.ReadAsync().WithTimeout()).ShouldBe(_frontState);
        _client.Requests.ShouldBe(1);

        _time.Advance(TimeSpan.FromSeconds(1));
        await _reader.ReadAsync().WithTimeout();
        _client.Requests.ShouldBe(2);
    }

    [Fact]
    public async Task OnceItAnswers_IsAskedOnEveryRead()
    {
        _client.ConnectedWindow = _front;
        await _reader.ReadAsync().WithTimeout();
        _time.Advance(TimeSpan.FromSeconds(15));

        _client.Reply = FileState;
        await _reader.ReadAsync().WithTimeout();
        await _reader.ReadAsync().WithTimeout();

        _client.Requests.ShouldBe(3);
    }

    [Fact]
    public async Task NewlyOpenedWindow_IsAskedStraightAway()
    {
        _client.ConnectedWindow = _front;
        await _reader.ReadAsync().WithTimeout();

        // SumatraPDF restarted: the old window is gone and a new one is open.
        IntPtr restarted = 300;
        _windows.SetFrames(restarted);
        await _reader.ReadAsync().WithTimeout();

        _client.Requests.ShouldBe(2);
    }

    [Fact]
    public async Task RecordsTheWindowTheRequestReached_NotTheOneExpected()
    {
        // No conversation yet, so the topmost window is expected, but the request connects to the other one.
        _client.OnRequest = () => _client.ConnectedWindow = _back;

        (await _reader.ReadAsync().WithTimeout()).ShouldBe(_backState);
        (await _reader.ReadAsync().WithTimeout()).ShouldBe(_backState);

        // The second read doesn't ask again, because the first request already reached this window and got no answer.
        _client.Requests.ShouldBe(1);
    }

    [Fact]
    public async Task RecordsTheExpectedWindow_WhenTheOneReachedCantBeTold()
    {
        await _reader.ReadAsync().WithTimeout();
        await _reader.ReadAsync().WithTimeout();

        _client.Requests.ShouldBe(1);
        _windows.ReadWindows.ShouldBe([_front, _front]);
    }
}

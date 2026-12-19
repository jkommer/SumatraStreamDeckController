using BarRaider.SdTools;
using Shouldly;
using SumatraStreamDeckController.Actions;

namespace SumatraStreamDeckController.Tests.Actions;

public class ViewKeyActionTests
{
    private readonly FakeSdConnection _connection = new();
    private readonly FakeSumatraClient _client = new();
    private readonly FakeStateSource _states = new();

    [Theory]
    [InlineData(SumatraLayout.SinglePage)]
    [InlineData(SumatraLayout.Facing)]
    [InlineData(SumatraLayout.Book)]
    public void ImageStateFor_IsGrey_WithoutADocument(SumatraLayout layout)
    {
        ViewKeyAction.ImageStateFor(SumatraState.None, layout).ShouldBe(ViewKeyAction.OffState);
    }

    [Theory]
    [InlineData(SumatraLayout.SinglePage)]
    [InlineData(SumatraLayout.Facing)]
    [InlineData(SumatraLayout.Book)]
    public void ImageStateFor_IsNormal_WhenADocumentIsOpenButTheLayoutIsUnknown(SumatraLayout layout)
    {
        ViewKeyAction.ImageStateFor(new("vol01", "1", 1, 30), layout).ShouldBe(ViewKeyAction.OnState);
    }

    [Theory]
    [InlineData(SumatraLayout.SinglePage, SumatraLayout.SinglePage, ViewKeyAction.OnState)]
    [InlineData(SumatraLayout.SinglePage, SumatraLayout.Facing, ViewKeyAction.OffState)]
    [InlineData(SumatraLayout.SinglePage, SumatraLayout.Book, ViewKeyAction.OffState)]
    [InlineData(SumatraLayout.Facing, SumatraLayout.SinglePage, ViewKeyAction.OffState)]
    [InlineData(SumatraLayout.Facing, SumatraLayout.Facing, ViewKeyAction.OnState)]
    [InlineData(SumatraLayout.Facing, SumatraLayout.Book, ViewKeyAction.OffState)]
    [InlineData(SumatraLayout.Book, SumatraLayout.SinglePage, ViewKeyAction.OffState)]
    [InlineData(SumatraLayout.Book, SumatraLayout.Facing, ViewKeyAction.OffState)]
    [InlineData(SumatraLayout.Book, SumatraLayout.Book, ViewKeyAction.OnState)]
    public void ImageStateFor_IsNormal_OnlyForTheKeysLayout(SumatraLayout key, SumatraLayout active, uint expected)
    {
        ViewKeyAction.ImageStateFor(new("vol01", "1", 1, 30, active), key).ShouldBe(expected);
    }

    [Fact]
    public async Task SetsTheImage_OnlyWhenItChanges()
    {
        using var action = CreateAction(SumatraLayout.Book);

        await _states.RaiseAsync(SumatraState.None);
        await _states.RaiseAsync(new("vol01", "1", 1, 30, SumatraLayout.Book));
        await _states.RaiseAsync(new("vol01", "2", 2, 30, SumatraLayout.Book));
        await _states.RaiseAsync(new("vol01", "2", 2, 30, SumatraLayout.Facing));

        _connection.ImageStates.ShouldBe([ViewKeyAction.OffState, ViewKeyAction.OnState, ViewKeyAction.OffState]);
    }

    [Fact]
    public async Task AnImageThatFailedToSet_IsReportedAndSetAgain()
    {
        using var action = CreateAction(SumatraLayout.Book);
        var state = new SumatraState("vol01", "1", 1, 30, SumatraLayout.Book);
        _connection.UpdatesToFail = 1;

        (await _states.RaiseAsync(state)).ShouldBe([false]);
        (await _states.RaiseAsync(state)).ShouldBe([true]);

        _connection.ImageStates.ShouldBe([ViewKeyAction.OnState]);
    }

    [Fact]
    public void KeyPressed_SendsTheCommand()
    {
        using var action = CreateAction(SumatraLayout.Facing);

        action.KeyPressed(null!);

        _client.Executed.ShouldBe(["[CmdTest]"]);
    }

    [Fact]
    public void Dispose_Unsubscribes()
    {
        var action = CreateAction(SumatraLayout.Facing);

        action.Dispose();

        _states.Subscribers.ShouldBe(0);
    }

    private TestViewKeyAction CreateAction(SumatraLayout layout) => new(_connection, TestPayloads.Initial(), _client, _states, layout);

    /// <summary>A view key for any layout, sending <c>[CmdTest]</c>.</summary>
    private sealed class TestViewKeyAction(ISDConnection connection, InitialPayload payload, ISumatraClient client,
        ISumatraStateSource states, SumatraLayout layout)
        : ViewKeyAction(connection, payload, client, states)
    {
        protected override string Command => "[CmdTest]";
        protected override SumatraLayout Layout => layout;
    }
}

using BarRaider.SdTools;
using Shouldly;
using SumatraStreamDeckController.Actions;
using SumatraStreamDeckController.Dde;
using SumatraStreamDeckController.State;
using SumatraStreamDeckController.Tests.Dde;
using SumatraStreamDeckController.Tests.State;

namespace SumatraStreamDeckController.Tests.Actions;

public class LayoutKeyActionTests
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
        LayoutKeyAction
            .ImageStateFor(SumatraState.None, layout)
            .ShouldBe(LayoutKeyAction.GreyedOutImage);
    }

    [Theory]
    [InlineData(SumatraLayout.SinglePage)]
    [InlineData(SumatraLayout.Facing)]
    [InlineData(SumatraLayout.Book)]
    public void ImageStateFor_IsNormal_WhenADocumentIsOpenButTheLayoutIsUnknown(SumatraLayout layout)
    {
        LayoutKeyAction
            .ImageStateFor(new("vol01", "1", 1, 30), layout)
            .ShouldBe(LayoutKeyAction.NormalImage);
    }

    [Theory]
    [InlineData(SumatraLayout.SinglePage, SumatraLayout.SinglePage, LayoutKeyAction.NormalImage)]
    [InlineData(SumatraLayout.SinglePage, SumatraLayout.Facing, LayoutKeyAction.GreyedOutImage)]
    [InlineData(SumatraLayout.SinglePage, SumatraLayout.Book, LayoutKeyAction.GreyedOutImage)]
    [InlineData(SumatraLayout.Facing, SumatraLayout.SinglePage, LayoutKeyAction.GreyedOutImage)]
    [InlineData(SumatraLayout.Facing, SumatraLayout.Facing, LayoutKeyAction.NormalImage)]
    [InlineData(SumatraLayout.Facing, SumatraLayout.Book, LayoutKeyAction.GreyedOutImage)]
    [InlineData(SumatraLayout.Book, SumatraLayout.SinglePage, LayoutKeyAction.GreyedOutImage)]
    [InlineData(SumatraLayout.Book, SumatraLayout.Facing, LayoutKeyAction.GreyedOutImage)]
    [InlineData(SumatraLayout.Book, SumatraLayout.Book, LayoutKeyAction.NormalImage)]
    public void ImageStateFor_IsNormal_OnlyForTheKeysLayout(SumatraLayout key, SumatraLayout active, uint expected)
    {
        LayoutKeyAction
            .ImageStateFor(new("vol01", "1", 1, 30, active), key)
            .ShouldBe(expected);
    }

    [Fact]
    public async Task SetsTheImage_OnlyWhenItChanges()
    {
        using var action = CreateAction(SumatraLayout.Book);

        await _states.RaiseAsync(SumatraState.None);
        await _states.RaiseAsync(new("vol01", "1", 1, 30, SumatraLayout.Book));
        await _states.RaiseAsync(new("vol01", "2", 2, 30, SumatraLayout.Book));
        await _states.RaiseAsync(new("vol01", "2", 2, 30, SumatraLayout.Facing));

        _connection.ImageStates.ShouldBe([LayoutKeyAction.GreyedOutImage, LayoutKeyAction.NormalImage, LayoutKeyAction.GreyedOutImage]);
    }

    [Fact]
    public async Task AnImageThatFailedToSet_IsReportedAndSetAgain()
    {
        using var action = CreateAction(SumatraLayout.Book);
        var state = new SumatraState("vol01", "1", 1, 30, SumatraLayout.Book);
        _connection.UpdatesToFail = 1;

        (await _states.RaiseAsync(state)).ShouldBe([false]);
        (await _states.RaiseAsync(state)).ShouldBe([true]);

        _connection.ImageStates.ShouldBe([LayoutKeyAction.NormalImage]);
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

    private TestLayoutKeyAction CreateAction(SumatraLayout layout) => new(_connection, TestPayloads.Initial(), _client, _states, layout);

    /// <summary>A view key for any layout, sending <c>[CmdTest]</c>.</summary>
    private sealed class TestLayoutKeyAction(ISDConnection connection, InitialPayload payload, ISumatraClient client,
        ISumatraStateSource states, SumatraLayout layout)
        : LayoutKeyAction(connection, payload, client, states)
    {
        protected override string Command => "[CmdTest]";
        protected override SumatraLayout Layout => layout;
    }
}

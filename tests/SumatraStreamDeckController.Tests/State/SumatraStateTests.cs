using System.Globalization;
using Shouldly;
using SumatraStreamDeckController.State;

namespace SumatraStreamDeckController.Tests.State;

public class SumatraStateTests
{
    private const string Reply = """
        path: C:\Comics\Some Series\vol01.cbz
        page: 3
        pageCount: 30
        zoom: 150
        view: book view
        sumver: 3.7
        """;

    [Fact]
    public void ParseFileState_ReadsEveryValue()
    {
        var state = SumatraState.ParseFileState(Reply);

        state.ShouldBe(new("vol01", "3", 3, 30, SumatraLayout.Book, 150));
    }

    [Fact]
    public void ParseFileState_ReadsCrlfLines()
    {
        var state = SumatraState.ParseFileState(Reply.ReplaceLineEndings("\r\n"));

        state.ShouldBe(new("vol01", "3", 3, 30, SumatraLayout.Book, 150));
    }

    [Fact]
    public void ParseFileState_SplitsEachLineAtItsFirstColon_SoThePathKeepsItsDriveLetter()
    {
        var state = SumatraState.ParseFileState("path:D:\\Books\\Some Book.v2.pdf\npage:1\npageCount:2");

        state.FileName.ShouldBe("Some Book.v2");
        state.PageCount.ShouldBe(2);
    }

    [Theory]
    [InlineData("error: file not loaded")]
    [InlineData("error: file not loaded\n")]
    [InlineData("path: C:\\a.pdf\nerror: something")]
    [InlineData("")]
    [InlineData("page: 3\npageCount: 30")]
    [InlineData("garbage without colons")]
    public void ParseFileState_ReturnsNone_ForAnErrorOrWithoutAPath(string reply)
    {
        SumatraState
            .ParseFileState(reply)
            .ShouldBe(SumatraState.None);
    }

    [Theory]
    [InlineData("single page", SumatraLayout.SinglePage)]
    [InlineData("continuous", SumatraLayout.SinglePage)]
    [InlineData("facing", SumatraLayout.Facing)]
    [InlineData("continuous facing", SumatraLayout.Facing)]
    [InlineData("book view", SumatraLayout.Book)]
    [InlineData("continuous book view", SumatraLayout.Book)]
    [InlineData("Book View", SumatraLayout.Book)]
    public void ParseFileState_ReadsTheView(string view, SumatraLayout layout)
    {
        SumatraState
            .ParseFileState($"path: a.cbz\nview: {view}").Layout
            .ShouldBe(layout);
    }

    [Theory]
    [InlineData("view:")]
    [InlineData("sumver: 3.7")]
    public void ParseFileState_LeavesTheLayoutUnknown_WithoutAView(string line)
    {
        SumatraState
            .ParseFileState($"path: a.cbz\n{line}").Layout
            .ShouldBeNull();
    }

    [Theory]
    [InlineData("-1", SumatraState.ZoomFitPage)]
    [InlineData("-2", SumatraState.ZoomFitWidth)]
    [InlineData("-3", SumatraState.ZoomFitContent)]
    [InlineData("100", 100.0)]
    [InlineData("12.5", 12.5)]
    [InlineData("6400", 6400.0)]
    public void ParseFileState_ReadsTheZoom(string zoom, double expected)
    {
        SumatraState
            .ParseFileState($"path: a.cbz\nzoom: {zoom}").Zoom
            .ShouldBe(expected);
    }

    [Theory]
    [InlineData("zoom: fit")]
    [InlineData("zoom:")]
    [InlineData("view: single page")]
    public void ParseFileState_LeavesTheZoomUnknown_WithoutANumber(string line)
    {
        SumatraState
            .ParseFileState($"path: a.cbz\n{line}").Zoom
            .ShouldBeNull();
    }

    [Fact]
    public void ParseFileState_ReadsTheZoomWhateverTheCurrentCulture()
    {
        var culture = CultureInfo.CurrentCulture;

        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("de-DE");

            SumatraState
                .ParseFileState("path: a.cbz\nzoom: 12.5").Zoom
                .ShouldBe(12.5);
        }
        finally
        {
            CultureInfo.CurrentCulture = culture;
        }
    }

    [Fact]
    public void ParseFileState_KeepsAPageLabel_ButHasNoPageNumberForIt()
    {
        var state = SumatraState.ParseFileState("path: a.pdf\npage: iv\npageCount: 200");

        state.Page.ShouldBe("iv");
        state.PageNumber.ShouldBe(0);
        state.PageCount.ShouldBe(200);
    }

    [Fact]
    public void ParseFileState_LeavesMissingNumbersAtZero()
    {
        var state = SumatraState.ParseFileState("path: a.pdf");

        state.ShouldBe(new("a", "", 0, 0));
    }

    [Fact]
    public void ParseFileState_IgnoresUnknownKeysAndKeyCase()
    {
        var state = SumatraState.ParseFileState("PATH: a.pdf\nPage: 2\npagecount: 4\nfuture: thing");

        state.ShouldBe(new("a", "2", 2, 4));
    }
}

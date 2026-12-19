using System.Globalization;

namespace SumatraStreamDeckController.State;

/// <summary>SumatraPDF's page layout. Continuous and non-continuous versions count as the same layout.</summary>
public enum SumatraLayout
{
    SinglePage,
    Facing,
    Book,
}

/// <summary>
/// What SumatraPDF is showing. <see cref="None"/> when it isn't running or has no document open.
/// On SumatraPDF before 3.7 only the file name and page are known (read from its window), and <see cref="Layout"/> and <see cref="Zoom"/> are null.
/// </summary>
/// <param name="FileName">The current document's file name, without extension.</param>
/// <param name="Page">The page as SumatraPDF shows it: usually the page number, or a page label for documents that have them.</param>
/// <param name="PageNumber">The page number, 0 if unknown.</param>
/// <param name="PageCount">The number of pages, 0 if unknown.</param>
/// <param name="Layout">The page layout; null if unknown.</param>
/// <param name="Zoom">The zoom in percent, or a <see cref="ZoomFitPage"/>-style constant; null if unknown.</param>
public readonly record struct SumatraState(string FileName, string Page, int PageNumber, int PageCount, SumatraLayout? Layout = null, double? Zoom = null)
{
    public const double ZoomFitPage = -1;
    public const double ZoomFitWidth = -2;
    public const double ZoomFitContent = -3;

    public static SumatraState None { get; } = new("", "", 0, 0);

    /// <summary>
    /// Reads SumatraPDF 3.7's reply to <c>[GetFileState]</c>: lines of <c>key: value</c> (path, page, pageCount, zoom,
    /// view, sumver), or a single <c>error: ...</c> line when no document is open. Returns <see cref="None"/> for an error.
    /// </summary>
    public static SumatraState ParseFileState(string reply)
    {
        var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        foreach (var line in reply.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var colon = line.IndexOf(':');

            if (colon > 0)
            {
                values[line[..colon].Trim()] = line[(colon + 1)..].Trim();
            }
        }

        if (values.ContainsKey("error") || !values.TryGetValue("path", out var path))
        {
            return None;
        }

        var page = values.GetValueOrDefault("page", "");

        return new(
            FileName: Path.GetFileNameWithoutExtension(path),
            Page: page,
            PageNumber: ParseInt(page),
            PageCount: ParseInt(values.GetValueOrDefault("pageCount")),
            Layout: ParseLayout(values.GetValueOrDefault("view")),
            Zoom: double.TryParse(values.GetValueOrDefault("zoom"), NumberStyles.Float, CultureInfo.InvariantCulture, out var zoom) ? zoom : null);
    }

    /// <summary>"single page", "continuous", "facing", "continuous facing", "book view", ...</summary>
    private static SumatraLayout? ParseLayout(string? view) => view switch
    {
        null or "" => null,
        _ when view.Contains("book", StringComparison.OrdinalIgnoreCase) => SumatraLayout.Book,
        _ when view.Contains("facing", StringComparison.OrdinalIgnoreCase) => SumatraLayout.Facing,
        _ => SumatraLayout.SinglePage,
    };

    private static int ParseInt(string? text) => int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var value) ? value : 0;
}

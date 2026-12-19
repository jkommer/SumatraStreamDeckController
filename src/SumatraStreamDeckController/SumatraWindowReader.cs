using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;

namespace SumatraStreamDeckController;

/// <summary>
/// Finds SumatraPDF's frame windows, and reads the current file and page from one: the fallback for SumatraPDF before
/// 3.7, which can't be asked over DDE.
/// <para>
/// The file name comes from the window title ("name.cbz - SumatraPDF"). The page comes from the page box in the
/// toolbar and the " / 30" label next to it, which SumatraPDF keeps up to date even while the toolbar is hidden,
/// e.g. in fullscreen. This depends on SumatraPDF's window layout (checked with 3.5.2 and 3.6), not on a documented API.
/// </para>
/// </summary>
public static partial class SumatraWindowReader
{
    private const string FrameClass = "SUMATRA_PDF_FRAME";
    private const string TitleSuffix = " - SumatraPDF";
    private const uint TextTimeoutMs = 200;

    [GeneratedRegex(@"/\s*(\d+)")]
    private static partial Regex PageCountPattern();

    /// <summary>The topmost SumatraPDF window, or zero if none is open; cheap, no messages are sent.</summary>
    public static IntPtr FindWindow() => FindWindowEx(IntPtr.Zero, IntPtr.Zero, FrameClass, null);

    /// <summary>Whether <paramref name="window"/> is (still) a SumatraPDF frame window; cheap, no messages are sent.</summary>
    public static bool IsFrame(IntPtr window) => window != IntPtr.Zero && IsWindow(window) && GetClass(window) == FrameClass;

    /// <summary>
    /// The SumatraPDF frame window behind <paramref name="window"/>, a DDE partner window: the window itself if it is
    /// a frame (SumatraPDF answers DDE from its frame window, checked with 3.5.2 and 3.7), else the topmost frame of
    /// the same process, in case a SumatraPDF version ever answers from a helper window. Zero if there is none.
    /// </summary>
    public static IntPtr FrameOf(IntPtr window)
    {
        if (window == IntPtr.Zero || IsFrame(window))
        {
            return window;
        }

        if (GetWindowThreadProcessId(window, out var processId) == 0)
        {
            return IntPtr.Zero;
        }

        for (var frame = FindWindow(); frame != IntPtr.Zero; frame = FindWindowEx(IntPtr.Zero, frame, FrameClass, null))
        {
            if (GetWindowThreadProcessId(frame, out var frameProcessId) != 0 && frameProcessId == processId)
            {
                return frame;
            }
        }

        return IntPtr.Zero;
    }

    /// <summary>
    /// Whether at least one SumatraPDF window is open and not known to be hung; cheap, no messages are sent. Only a
    /// way to skip a DDE connect that can't succeed, not a protection against a connect that stalls: Windows calls a
    /// window hung only once it hasn't taken its messages for about 5 seconds, so a SumatraPDF that has only just got
    /// busy still counts as responsive, and one responsive SumatraPDF window is enough however many others are hung.
    /// </summary>
    public static bool AnyResponsiveWindow()
    {
        for (var frame = FindWindow(); frame != IntPtr.Zero; frame = FindWindowEx(IntPtr.Zero, frame, FrameClass, null))
        {
            if (!IsHungAppWindow(frame))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Reads SumatraPDF frame window <paramref name="frame"/>. Never throws; returns <see cref="SumatraState.None"/> if there is nothing to read.</summary>
    public static SumatraState Read(IntPtr frame)
    {
        try
        {
            if (frame == IntPtr.Zero)
            {
                return SumatraState.None;
            }

            var title = GetText(frame);
            if (!title.EndsWith(TitleSuffix, StringComparison.Ordinal))
            {
                // Just "SumatraPDF": no document open (e.g. the Home tab).
                return SumatraState.None;
            }

            var fileName = Path.GetFileNameWithoutExtension(title[..^TitleSuffix.Length].Trim());

            var rebar = FindWindowEx(frame, IntPtr.Zero, "ReBarWindow32", null);
            var toolbar = rebar == IntPtr.Zero ? IntPtr.Zero : FindWindowEx(rebar, IntPtr.Zero, "ToolbarWindow32", null);
            if (toolbar == IntPtr.Zero)
            {
                return new(fileName, "", 0, 0);
            }

            // The page box is the toolbar's first edit control (the second is the search box).
            var pageBox = FindWindowEx(toolbar, IntPtr.Zero, "Edit", null);
            var page = pageBox == IntPtr.Zero ? "" : GetText(pageBox).Trim();

            var pageCount = 0;
            for (var label = FindWindowEx(toolbar, IntPtr.Zero, "Static", null);
                 label != IntPtr.Zero;
                 label = FindWindowEx(toolbar, label, "Static", null))
            {
                var match = PageCountPattern().Match(GetText(label));
                if (match.Success)
                {
                    pageCount = int.Parse(match.Groups[1].Value);
                    break;
                }
            }

            return new(fileName, page, int.TryParse(page, out var number) ? number : 0, pageCount);
        }
        catch (Exception)
        {
            return SumatraState.None;
        }
    }

    /// <summary>
    /// Reads a window's text with WM_GETTEXT, which works across processes for standard controls (GetWindowText
    /// doesn't). Gives up quickly if SumatraPDF is hung rather than blocking the caller.
    /// </summary>
    private static string GetText(IntPtr window)
    {
        var buffer = new StringBuilder(512);
        return SendMessageTimeout(window, WM_GETTEXT, buffer.Capacity, buffer, SMTO_ABORTIFHUNG, TextTimeoutMs, out _) == IntPtr.Zero
            ? ""
            : buffer.ToString();
    }

    /// <summary>A window's class name; reading it sends no message, so it can't block on a hung window.</summary>
    private static string GetClass(IntPtr window)
    {
        var buffer = new StringBuilder(64);
        return GetClassName(window, buffer, buffer.Capacity) > 0 ? buffer.ToString() : "";
    }

    private const uint WM_GETTEXT = 0x000D;
    private const uint SMTO_ABORTIFHUNG = 0x0002;

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr FindWindowEx(IntPtr parent, IntPtr childAfter, string className, string? windowName);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr SendMessageTimeout(IntPtr window, uint message, nint wParam, StringBuilder lParam,
        uint flags, uint timeoutMs, out nint result);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetClassName(IntPtr window, StringBuilder className, int maxCount);

    [DllImport("user32.dll")]
    private static extern bool IsWindow(IntPtr window);

    [DllImport("user32.dll")]
    private static extern bool IsHungAppWindow(IntPtr window);

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr window, out uint processId);
}

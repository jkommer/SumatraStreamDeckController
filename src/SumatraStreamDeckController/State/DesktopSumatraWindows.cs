namespace SumatraStreamDeckController.State;

/// <summary>The SumatraPDF windows on the desktop.</summary>
internal sealed class DesktopSumatraWindows : ISumatraWindows
{
    public static DesktopSumatraWindows Instance { get; } = new();

    private DesktopSumatraWindows()
    {
    }

    public IntPtr FindWindow() => SumatraWindowReader.FindWindow();

    public bool IsFrame(IntPtr window) => SumatraWindowReader.IsFrame(window);

    public IntPtr FrameOf(IntPtr window) => SumatraWindowReader.FrameOf(window);

    public bool AnyResponsiveWindow() => SumatraWindowReader.AnyResponsiveWindow();

    public SumatraState Read(IntPtr frame) => SumatraWindowReader.Read(frame);
}

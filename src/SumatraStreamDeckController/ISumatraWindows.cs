namespace SumatraStreamDeckController;

/// <summary>
/// What <see cref="SumatraDdeClient"/> and <see cref="SumatraStateReader"/> need to know about SumatraPDF's windows.
/// <see cref="DesktopSumatraWindows"/> looks at the real ones (<see cref="SumatraWindowReader"/>); tests use a fake, so
/// they don't depend on what is open on the desktop.
/// </summary>
internal interface ISumatraWindows
{
    /// <inheritdoc cref="SumatraWindowReader.FindWindow"/>
    IntPtr FindWindow();

    /// <inheritdoc cref="SumatraWindowReader.IsFrame"/>
    bool IsFrame(IntPtr window);

    /// <inheritdoc cref="SumatraWindowReader.FrameOf"/>
    IntPtr FrameOf(IntPtr window);

    /// <inheritdoc cref="SumatraWindowReader.AnyResponsiveWindow"/>
    bool AnyResponsiveWindow();

    /// <inheritdoc cref="SumatraWindowReader.Read"/>
    SumatraState Read(IntPtr frame);
}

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

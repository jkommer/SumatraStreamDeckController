using SumatraStreamDeckController.Dde;

namespace SumatraStreamDeckController.State;

/// <summary>
/// What <see cref="SumatraDdeClient"/> and <see cref="SumatraStateReader"/> need to know about SumatraPDF's windows.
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

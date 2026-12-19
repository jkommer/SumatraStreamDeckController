namespace SumatraStreamDeckController.Dde;

/// <summary>
/// What the actions and the state reader need from SumatraPDF's DDE interface. 
/// </summary>
public interface ISumatraClient
{
    /// <summary>Raised on a thread-pool thread after SumatraPDF accepted a command.</summary>
    event Action? CommandExecuted;

    /// <summary>
    /// The SumatraPDF frame window (<c>SUMATRA_PDF_FRAME</c>) DDE last connected to, or zero if there hasn't been one or
    /// it is unknown. With several SumatraPDF windows open, this isn't necessarily the topmost one. The window may have
    /// been closed since, so check before using it.
    /// </summary>
    IntPtr ConnectedWindow { get; }

    /// <summary>
    /// Sends <paramref name="command"/>, e.g. <c>[CmdGoToNextPage]</c>. The task completes with true once SumatraPDF
    /// has accepted it, and with false if SumatraPDF is not running, rejected it, or did not answer in time. It never faults.
    /// </summary>
    Task<bool> ExecuteAsync(string command);

    /// <summary>
    /// Asks SumatraPDF for <paramref name="item"/>, e.g. <c>[GetFileState]</c>. The task completes with SumatraPDF's
    /// reply, or null if SumatraPDF is not running, doesn't support requests (before 3.7) or did not answer in time.
    /// It never faults.
    /// </summary>
    Task<string?> RequestAsync(string item);
}

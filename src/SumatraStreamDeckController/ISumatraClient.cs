namespace SumatraStreamDeckController;

/// <summary>
/// What the actions and the state reader need from SumatraPDF's DDE interface. <see cref="SumatraDdeClient"/> is the
/// real one; tests use a fake, so they need neither SumatraPDF nor DDE.
/// </summary>
public interface ISumatraClient
{
    /// <summary>Raised on a thread-pool thread after SumatraPDF accepted a command.</summary>
    event Action? CommandExecuted;

    /// <summary>
    /// The SumatraPDF frame window (<c>SUMATRA_PDF_FRAME</c>) that DDE last talked to, or zero if it hasn't talked to
    /// one yet or couldn't tell which one the last conversation reached. It is the window the commands went to, which
    /// with several SumatraPDF windows open needn't be the topmost one. It may have been closed since: check before
    /// using it.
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

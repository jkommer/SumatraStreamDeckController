namespace SumatraStreamDeckController.Dde;

/// <summary>
/// The DDE operations <see cref="SumatraDdeClient"/> needs. 
/// <para>
/// Every member is called on the client's DDE thread only, <see cref="Initialize"/> first: DDEML handles belong to the
/// thread that created them.
/// </para>
/// </summary>
internal interface IDdeTransport
{
    /// <summary>Sets DDE up for the calling thread. Returns 0, or the DDEML error if that failed.</summary>
    uint Initialize();

    /// <summary>Releases what <see cref="Initialize"/> set up.</summary>
    void Uninitialize();

    /// <summary>
    /// Opens a conversation with SumatraPDF (service <c>SUMATRA</c>, topic <c>control</c>). Returns its handle, or
    /// zero if none could be opened (see <see cref="LastError"/>). Can block for as long as some top-level window
    /// takes to answer (see <see cref="SumatraDdeClient"/>).
    /// </summary>
    IntPtr Connect();

    /// <summary>The window at the other end of <paramref name="conversation"/>, or zero if it can't be told.</summary>
    IntPtr PartnerWindow(IntPtr conversation);

    /// <summary>Sends command <paramref name="command"/>. Returns 0 once it is accepted, else the DDEML error.</summary>
    uint Execute(IntPtr conversation, string command, uint timeoutMs);

    /// <summary>Asks for <paramref name="item"/>. Returns the reply, or null with the DDEML error.</summary>
    (string? Reply, uint Error) Request(IntPtr conversation, string item, uint timeoutMs);

    /// <summary>Closes <paramref name="conversation"/>.</summary>
    void Disconnect(IntPtr conversation);

    /// <summary>The DDEML error of the last failed call.</summary>
    uint LastError();
}

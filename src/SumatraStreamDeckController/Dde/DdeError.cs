namespace SumatraStreamDeckController.Dde;

/// <summary>The DDEML errors <see cref="SumatraDdeClient"/> tells apart.</summary>
internal static class DdeError
{
    /// <summary>A request wasn't answered in time.</summary>
    public const uint DataAckTimeout = 0x4002;

    /// <summary>A command wasn't answered in time.</summary>
    public const uint ExecAckTimeout = 0x4005;

    /// <summary>The partner answered, but didn't do it.</summary>
    public const uint NotProcessed = 0x4009;
}

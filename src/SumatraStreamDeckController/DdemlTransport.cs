using System.Runtime.InteropServices;
using System.Text;

namespace SumatraStreamDeckController;

/// <summary>
/// The DDE operations <see cref="SumatraDdeClient"/> is built from: <see cref="DdemlTransport"/> is the real one, and
/// tests use a fake to check the client's queueing, deadline and reconnect logic without DDE or SumatraPDF.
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

/// <summary>DDE through Windows' DDEML, as a client only.</summary>
internal sealed class DdemlTransport : IDdeTransport
{
    private const string Service = "SUMATRA";
    private const string Topic = "control";

    private uint _instance;

    public uint Initialize() => Native.DdeInitializeW(ref _instance, Native.Callback, Native.APPCMD_CLIENTONLY, 0);

    public void Uninitialize() => Native.DdeUninitialize(_instance);

    public IntPtr Connect()
    {
        var service = Native.DdeCreateStringHandleW(_instance, Service, Native.CP_WINUNICODE);
        var topic = Native.DdeCreateStringHandleW(_instance, Topic, Native.CP_WINUNICODE);
        try
        {
            return Native.DdeConnect(_instance, service, topic, IntPtr.Zero);
        }
        finally
        {
            Native.DdeFreeStringHandle(_instance, service);
            Native.DdeFreeStringHandle(_instance, topic);
        }
    }

    public IntPtr PartnerWindow(IntPtr conversation)
    {
        var info = new Native.CONVINFO { cb = (uint)Marshal.SizeOf<Native.CONVINFO>() };
        return Native.DdeQueryConvInfo(conversation, Native.QID_SYNC, ref info) == 0 ? IntPtr.Zero : info.hwndPartner;
    }

    public uint Execute(IntPtr conversation, string command, uint timeoutMs)
    {
        var data = Encoding.Unicode.GetBytes(command + "\0");
        var result = Native.DdeClientTransaction(data, (uint)data.Length, conversation, IntPtr.Zero, 0,
            Native.XTYP_EXECUTE, timeoutMs, out _);

        return result != IntPtr.Zero ? 0 : Native.DdeGetLastError(_instance);
    }

    public (string? Reply, uint Error) Request(IntPtr conversation, string item, uint timeoutMs)
    {
        var itemHandle = Native.DdeCreateStringHandleW(_instance, item, Native.CP_WINUNICODE);
        IntPtr data;
        try
        {
            data = Native.DdeClientTransaction(null, 0, conversation, itemHandle, Native.CF_UNICODETEXT,
                Native.XTYP_REQUEST, timeoutMs, out _);
        }
        finally
        {
            Native.DdeFreeStringHandle(_instance, itemHandle);
        }

        if (data == IntPtr.Zero)
        {
            return (null, Native.DdeGetLastError(_instance));
        }

        try
        {
            var pointer = Native.DdeAccessData(data, out var size);
            try
            {
                return (Marshal.PtrToStringUni(pointer, (int)(size / 2)).TrimEnd('\0'), 0);
            }
            finally
            {
                Native.DdeUnaccessData(data);
            }
        }
        finally
        {
            Native.DdeFreeDataHandle(data);
        }
    }

    public void Disconnect(IntPtr conversation) => Native.DdeDisconnect(conversation);

    public uint LastError() => Native.DdeGetLastError(_instance);

    private static class Native
    {
        public const uint APPCMD_CLIENTONLY = 0x10;
        public const uint XTYP_EXECUTE = 0x4050;
        public const uint XTYP_REQUEST = 0x20B0;
        public const uint CF_UNICODETEXT = 13;
        public const int CP_WINUNICODE = 1200;
        public const uint QID_SYNC = 0xFFFFFFFF;

        public delegate IntPtr DdeCallback(uint type, uint format, IntPtr conversation, IntPtr hsz1, IntPtr hsz2,
            IntPtr data, IntPtr data1, IntPtr data2);

        /// <summary>A client-only instance gets no callbacks that need an answer. Static so the GC never collects it while DDEML holds it.</summary>
        public static readonly DdeCallback Callback = (_, _, _, _, _, _, _, _) => IntPtr.Zero;

        [DllImport("user32.dll")]
        public static extern uint DdeInitializeW(ref uint instance, DdeCallback callback, uint flags, uint reserved);

        [DllImport("user32.dll")]
        public static extern bool DdeUninitialize(uint instance);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern IntPtr DdeCreateStringHandleW(uint instance, string value, int codePage);

        [DllImport("user32.dll")]
        public static extern bool DdeFreeStringHandle(uint instance, IntPtr handle);

        [DllImport("user32.dll")]
        public static extern IntPtr DdeConnect(uint instance, IntPtr service, IntPtr topic, IntPtr context);

        [DllImport("user32.dll")]
        public static extern bool DdeDisconnect(IntPtr conversation);

        [DllImport("user32.dll")]
        public static extern IntPtr DdeClientTransaction(byte[]? data, uint length, IntPtr conversation, IntPtr item,
            uint format, uint type, uint timeoutMs, out uint result);

        [DllImport("user32.dll")]
        public static extern IntPtr DdeAccessData(IntPtr data, out uint size);

        [DllImport("user32.dll")]
        public static extern bool DdeUnaccessData(IntPtr data);

        [DllImport("user32.dll")]
        public static extern bool DdeFreeDataHandle(IntPtr data);

        [DllImport("user32.dll")]
        public static extern uint DdeGetLastError(uint instance);

        [DllImport("user32.dll")]
        public static extern uint DdeQueryConvInfo(IntPtr conversation, uint transaction, ref CONVINFO info);

        /// <summary>DDEML's CONVINFO. Only <see cref="hwndPartner"/> is used; the rest is there for the layout.</summary>
        [StructLayout(LayoutKind.Sequential)]
        public struct CONVINFO
        {
            public uint cb;
            public nuint hUser;
            public IntPtr hConvPartner;
            public IntPtr hszSvcPartner;
            public IntPtr hszServiceReq;
            public IntPtr hszTopic;
            public IntPtr hszItem;
            public uint wFmt;
            public uint wType;
            public uint wStatus;
            public uint wConvst;
            public uint wLastError;
            public IntPtr hConvList;
            public CONVCONTEXT ConvCtxt;
            public IntPtr hwnd;
            public IntPtr hwndPartner;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct CONVCONTEXT
        {
            public uint cb;
            public uint wFlags;
            public uint wCountryID;
            public int iCodePage;
            public uint dwLangID;
            public uint dwSecurity;
            public SECURITY_QUALITY_OF_SERVICE qos;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct SECURITY_QUALITY_OF_SERVICE
        {
            public uint Length;
            public int ImpersonationLevel;
            public byte ContextTrackingMode;
            public byte EffectiveOnly;
        }
    }
}

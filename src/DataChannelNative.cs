using System;
using System.Runtime.InteropServices;
using System.Text;

namespace Sts2Crossplay.EchoTest;

// Direct bindings to libdatachannel's C API (include/rtc/rtc.h). This is
// the minimal surface the echo test needs. Higher-level C# wrappers
// (PeerConnection class etc.) are out of scope — Plan 11e builds them.
// Function returns: 0 = ok, negative values are rtcError codes.
internal static class DataChannelNative
{
    // On Windows the library file is datachannel.dll; on Linux/Android
    // libdatachannel.so; on macOS libdatachannel.dylib. DllImport's
    // cross-platform resolver maps "datachannel" → lib prefix + platform
    // suffix automatically, so this single name covers all four platforms.
    private const string Lib = "datachannel";

    // ---- Callbacks ----
    // libdatachannel invokes these on an internal thread; the delegate
    // instance MUST be kept alive on the managed side (otherwise GC frees
    // the trampoline and the next native callback crashes). EchoTest.cs
    // pins delegates in static fields.

    public delegate void DescriptionCallback(int pc, IntPtr sdp, IntPtr type, IntPtr user);
    public delegate void CandidateCallback(int pc, IntPtr cand, IntPtr mid, IntPtr user);
    public delegate void StateChangeCallback(int pc, int state, IntPtr user);
    public delegate void DataChannelCallback(int pc, int dc, IntPtr user);
    public delegate void OpenCallback(int id, IntPtr user);
    public delegate void ClosedCallback(int id, IntPtr user);
    public delegate void MessageCallback(int id, IntPtr message, int size, IntPtr user);

    // ---- Peer connection lifecycle ----

    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
    public static extern int rtcCreatePeerConnection(ref RtcConfig config);

    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
    public static extern int rtcClosePeerConnection(int pc);

    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
    public static extern int rtcDeletePeerConnection(int pc);

    // ---- Data channel lifecycle ----

    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl,
               CharSet = CharSet.Ansi)]
    public static extern int rtcCreateDataChannel(int pc,
        [MarshalAs(UnmanagedType.LPStr)] string label);

    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
    public static extern int rtcClose(int id);

    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
    public static extern int rtcDeleteDataChannel(int dc);

    // ---- Callback registration ----

    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
    public static extern int rtcSetLocalDescriptionCallback(int pc, DescriptionCallback cb);

    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
    public static extern int rtcSetLocalCandidateCallback(int pc, CandidateCallback cb);

    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
    public static extern int rtcSetStateChangeCallback(int pc, StateChangeCallback cb);

    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
    public static extern int rtcSetDataChannelCallback(int pc, DataChannelCallback cb);

    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
    public static extern int rtcSetOpenCallback(int id, OpenCallback cb);

    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
    public static extern int rtcSetClosedCallback(int id, ClosedCallback cb);

    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
    public static extern int rtcSetMessageCallback(int id, MessageCallback cb);

    // ---- Description / candidate exchange ----

    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl,
               CharSet = CharSet.Ansi)]
    public static extern int rtcSetLocalDescription(int pc,
        [MarshalAs(UnmanagedType.LPStr)] string type);

    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl,
               CharSet = CharSet.Ansi)]
    public static extern int rtcSetRemoteDescription(int pc,
        [MarshalAs(UnmanagedType.LPStr)] string sdp,
        [MarshalAs(UnmanagedType.LPStr)] string type);

    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl,
               CharSet = CharSet.Ansi)]
    public static extern int rtcAddRemoteCandidate(int pc,
        [MarshalAs(UnmanagedType.LPStr)] string candidate,
        [MarshalAs(UnmanagedType.LPStr)] string mid);

    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
    public static extern int rtcGetSelectedCandidatePair(
        int pc,
        IntPtr local,
        int localSize,
        IntPtr remote,
        int remoteSize);

    // ---- Messaging ----

    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
    public static extern int rtcSendMessage(int id, byte[] data, int size);

    // ---- Config struct ----
    // Matches rtc::Configuration in libdatachannel's include/rtc/rtc.h.
    // Fields are in header-declared order; do not reorder.

    [StructLayout(LayoutKind.Sequential)]
    public struct RtcConfig
    {
        public IntPtr iceServers;        // const char **
        public int iceServersCount;
        public IntPtr proxyServer;       // const char *
        public IntPtr bindAddress;       // const char *

        public int certificateType;      // rtcCertificateType: 0=default
        public int iceTransportPolicy;   // rtcTransportPolicy: 0=all,1=relay
        public int enableIceTcp;         // bool
        public int enableIceUdpMux;      // bool
        public int disableAutoNegotiation;// bool
        public int forceMediaTransport;  // bool

        public ushort portRangeBegin;
        public ushort portRangeEnd;
        public int mtu;
        public int maxMessageSize;
    }

    // ---- Helper for ANSI strings returned from native callbacks ----

    public static string? AnsiToString(IntPtr ptr)
    {
        if (ptr == IntPtr.Zero) return null;
        return Marshal.PtrToStringAnsi(ptr);
    }
}

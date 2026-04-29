using System;
using System.Runtime.InteropServices;

namespace Sts2Crossplay.EchoTest.Signaling;

public sealed class NativePeerConnectionFactory : IPeerConnectionFactory
{
    private readonly string[] _iceServerUrls;

    public NativePeerConnectionFactory(string[]? iceServerUrls = null)
    {
        _iceServerUrls = iceServerUrls ?? ["stun:stun.l.google.com:19302"];
    }

    public IPeerConnection CreatePeerConnection(ulong localSteamId, ulong remoteSteamId, bool isHost)
    {
        var config = BuildConfig(_iceServerUrls);
        var pc = DataChannelNative.rtcCreatePeerConnection(ref config);
        if (pc < 0) throw new InvalidOperationException($"rtcCreatePeerConnection failed: {pc}");
        return new NativePeerConnection(pc);
    }

    private static DataChannelNative.RtcConfig BuildConfig(string[] iceServerUrls)
    {
        var arr = new IntPtr[iceServerUrls.Length];
        for (var i = 0; i < iceServerUrls.Length; i++)
        {
            arr[i] = Marshal.StringToCoTaskMemAnsi(iceServerUrls[i]);
        }
        GCHandle.Alloc(arr, GCHandleType.Pinned);
        return new DataChannelNative.RtcConfig
        {
            iceServers = Marshal.UnsafeAddrOfPinnedArrayElement(arr, 0),
            iceServersCount = arr.Length,
        };
    }
}

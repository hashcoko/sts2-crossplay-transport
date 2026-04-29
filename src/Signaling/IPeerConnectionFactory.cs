namespace Sts2Crossplay.EchoTest.Signaling;

public interface IPeerConnectionFactory
{
    IPeerConnection CreatePeerConnection(ulong localSteamId, ulong remoteSteamId, bool isHost);
}

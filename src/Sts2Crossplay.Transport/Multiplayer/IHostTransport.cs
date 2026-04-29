using System.Collections.Generic;
using MegaCrit.Sts2.Core.Entities.Multiplayer;
using MegaCrit.Sts2.Core.Multiplayer.Transport;

namespace Sts2Crossplay.Transport.Multiplayer;

public interface IHostTransport
{
    HostTransportType Type { get; }
    IEnumerable<ulong> ConnectedPeerIds { get; }
    bool IsConnected { get; }
    ulong NetId { get; }
    string? GetRawLobbyIdentifier();
    void Update();
    void SetHostIsClosed(bool isClosed);
    void SendMessageToClient(
        ulong peerId,
        byte[] bytes,
        int length,
        NetTransferMode mode,
        int channel = 0);
    void SendMessageToAll(
        byte[] bytes,
        int length,
        NetTransferMode mode,
        int channel = 0);
    void DisconnectClient(ulong peerId, NetError reason, bool now = false);
    void StopHost(NetError reason, bool now = false);
}

using System.Collections.Generic;
using MegaCrit.Sts2.Core.Entities.Multiplayer;
using MegaCrit.Sts2.Core.Multiplayer.Transport;
using MegaCrit.Sts2.Core.Multiplayer.Transport.Steam;
using Steamworks;

namespace Sts2Crossplay.Transport.Multiplayer;

public sealed class SteamHostTransport : IHostTransport
{
    private readonly SteamHost _host;

    public SteamHostTransport(SteamHost host)
    {
        _host = host;
    }

    public HostTransportType Type => HostTransportType.Steam;
    public IEnumerable<ulong> ConnectedPeerIds => _host.ConnectedPeerIds;
    public bool IsConnected => _host.IsConnected;
    public ulong NetId => _host.NetId;
    public CSteamID? LobbyId => _host.LobbyId;

    public string? GetRawLobbyIdentifier() => _host.GetRawLobbyIdentifier();

    public void Update() => _host.Update();

    public void SetHostIsClosed(bool isClosed) => _host.SetHostIsClosed(isClosed);

    public void SendMessageToClient(
        ulong peerId,
        byte[] bytes,
        int length,
        NetTransferMode mode,
        int channel = 0) =>
        _host.SendMessageToClient(peerId, bytes, length, mode, channel);

    public void SendMessageToAll(
        byte[] bytes,
        int length,
        NetTransferMode mode,
        int channel = 0) =>
        _host.SendMessageToAll(bytes, length, mode, channel);

    public void DisconnectClient(ulong peerId, NetError reason, bool now = false) =>
        _host.DisconnectClient(peerId, reason, now);

    public void StopHost(NetError reason, bool now = false) =>
        _host.StopHost(reason, now);
}

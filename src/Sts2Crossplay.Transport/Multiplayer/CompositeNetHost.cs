using System;
using System.Collections.Generic;
using System.Linq;
using MegaCrit.Sts2.Core.Entities.Multiplayer;
using MegaCrit.Sts2.Core.Multiplayer.Transport;

namespace Sts2Crossplay.Transport.Multiplayer;

public sealed class CompositeNetHost : NetHost
{
    private readonly IHostTransport _steam;
    private readonly IHostTransport _webRtc;
    private readonly Dictionary<ulong, HostTransportType> _peerTransports = new();

    public CompositeNetHost(
        INetHostHandler handler,
        IHostTransport steam,
        IHostTransport webRtc)
        : base(handler)
    {
        _steam = steam;
        _webRtc = webRtc;
    }

    public override IEnumerable<ulong> ConnectedPeerIds =>
        _steam.ConnectedPeerIds.Concat(_webRtc.ConnectedPeerIds).Distinct();

    public override bool IsConnected => _steam.IsConnected || _webRtc.IsConnected;

    public override ulong NetId => _steam.NetId != 0 ? _steam.NetId : _webRtc.NetId;

    public override void Update()
    {
        _steam.Update();
        _webRtc.Update();
    }

    public override void SetHostIsClosed(bool isClosed)
    {
        _steam.SetHostIsClosed(isClosed);
        _webRtc.SetHostIsClosed(isClosed);
    }

    public override void SendMessageToClient(
        ulong peerId,
        byte[] bytes,
        int length,
        NetTransferMode mode,
        int channel = 0)
    {
        TransportForPeer(peerId).SendMessageToClient(peerId, bytes, length, mode, channel);
    }

    public override void SendMessageToAll(
        byte[] bytes,
        int length,
        NetTransferMode mode,
        int channel = 0)
    {
        _steam.SendMessageToAll(bytes, length, mode, channel);
        _webRtc.SendMessageToAll(bytes, length, mode, channel);
    }

    public override void DisconnectClient(ulong peerId, NetError reason, bool now = false)
    {
        if (!_peerTransports.TryGetValue(peerId, out var type))
        {
            return;
        }

        Transport(type).DisconnectClient(peerId, reason, now);
        _peerTransports.Remove(peerId);
    }

    public override void StopHost(NetError reason, bool now = false)
    {
        _steam.StopHost(reason, now);
        _webRtc.StopHost(reason, now);
        _peerTransports.Clear();
    }

    public override string? GetRawLobbyIdentifier() =>
        _steam.GetRawLobbyIdentifier() ?? _webRtc.GetRawLobbyIdentifier();

    internal void RegisterPeer(ulong peerId, HostTransportType type) =>
        _peerTransports[peerId] = type;

    internal void UnregisterPeer(ulong peerId) =>
        _peerTransports.Remove(peerId);

    internal void RegisterPeerForTest(ulong peerId, HostTransportType type) =>
        RegisterPeer(peerId, type);

    internal void OnInnerPeerConnectedForTest(ulong peerId, HostTransportType type)
    {
        RegisterPeer(peerId, type);
        _handler.OnPeerConnected(peerId);
    }

    private IHostTransport TransportForPeer(ulong peerId)
    {
        if (!_peerTransports.TryGetValue(peerId, out var type))
        {
            type = InferTransportForPeer(peerId)
                ?? throw new InvalidOperationException($"No transport registered for peer {peerId}.");
            _peerTransports[peerId] = type;
        }

        return Transport(type);
    }

    private HostTransportType? InferTransportForPeer(ulong peerId)
    {
        if (_steam.ConnectedPeerIds.Contains(peerId))
        {
            return HostTransportType.Steam;
        }

        if (_webRtc.ConnectedPeerIds.Contains(peerId))
        {
            return HostTransportType.WebRtc;
        }

        return null;
    }

    private IHostTransport Transport(HostTransportType type) =>
        type == HostTransportType.Steam ? _steam : _webRtc;
}

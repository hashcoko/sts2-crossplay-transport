using System.Collections.Generic;
using System.Linq;
using MegaCrit.Sts2.Core.Entities.Multiplayer;
using MegaCrit.Sts2.Core.Multiplayer.Transport;
using Sts2Crossplay.Transport.Multiplayer;
using Xunit;

namespace Sts2Crossplay.Transport.Tests;

public sealed class CompositeNetHostTests
{
    [Fact]
    public void ConnectedPeerIds_returns_union_without_duplicates()
    {
        var handler = new RecordingHostHandler();
        var steam = new FakeHostTransport(HostTransportType.Steam, 10, [100, 101]);
        var webRtc = new FakeHostTransport(HostTransportType.WebRtc, 10, [101, 102]);
        var host = new CompositeNetHost(handler, steam, webRtc);

        Assert.Equal([100UL, 101UL, 102UL], host.ConnectedPeerIds.OrderBy(x => x));
    }

    [Fact]
    public void SendMessageToClient_routes_to_registered_transport()
    {
        var handler = new RecordingHostHandler();
        var steam = new FakeHostTransport(HostTransportType.Steam, 10, []);
        var webRtc = new FakeHostTransport(HostTransportType.WebRtc, 10, []);
        var host = new CompositeNetHost(handler, steam, webRtc);
        host.RegisterPeerForTest(200, HostTransportType.WebRtc);

        host.SendMessageToClient(200, [1, 2, 3], 3, NetTransferMode.Reliable, 0);

        Assert.Empty(steam.Sent);
        Assert.Single(webRtc.Sent);
        Assert.Equal(200UL, webRtc.Sent[0].PeerId);
    }

    [Fact]
    public void SendMessageToClient_infers_transport_from_connected_peers()
    {
        var handler = new RecordingHostHandler();
        var steam = new FakeHostTransport(HostTransportType.Steam, 10, []);
        var webRtc = new FakeHostTransport(HostTransportType.WebRtc, 10, [200]);
        var host = new CompositeNetHost(handler, steam, webRtc);

        host.SendMessageToClient(200, [1, 2, 3], 3, NetTransferMode.Reliable, 0);

        Assert.Empty(steam.Sent);
        Assert.Single(webRtc.Sent);
        Assert.Equal(200UL, webRtc.Sent[0].PeerId);
    }

    [Fact]
    public void SendMessageToAll_dispatches_to_both_transports()
    {
        var handler = new RecordingHostHandler();
        var steam = new FakeHostTransport(HostTransportType.Steam, 10, [100]);
        var webRtc = new FakeHostTransport(HostTransportType.WebRtc, 10, [200]);
        var host = new CompositeNetHost(handler, steam, webRtc);

        host.SendMessageToAll([9], 1, NetTransferMode.Unreliable, 1);

        Assert.Single(steam.Broadcasts);
        Assert.Single(webRtc.Broadcasts);
    }

    [Fact]
    public void Handler_registration_tracks_transport_and_forwards_events()
    {
        var handler = new RecordingHostHandler();
        var steam = new FakeHostTransport(HostTransportType.Steam, 10, []);
        var webRtc = new FakeHostTransport(HostTransportType.WebRtc, 10, []);
        var host = new CompositeNetHost(handler, steam, webRtc);

        host.OnInnerPeerConnectedForTest(300, HostTransportType.Steam);

        host.SendMessageToClient(300, [1], 1, NetTransferMode.Reliable, 0);
        Assert.Equal([300UL], handler.Connected);
        Assert.Single(steam.Sent);
    }

    private sealed class RecordingHostHandler : INetHostHandler
    {
        public List<ulong> Connected { get; } = [];
        public List<ulong> Disconnected { get; } = [];
        public List<(ulong SenderId, byte[] Bytes, NetTransferMode Mode, int Channel)> Packets { get; } = [];
        public NetErrorInfo? HostDisconnected { get; private set; }

        public void OnPeerConnected(ulong peerId) => Connected.Add(peerId);

        public void OnPeerDisconnected(ulong peerId, NetErrorInfo info) =>
            Disconnected.Add(peerId);

        public void OnDisconnected(NetErrorInfo info) => HostDisconnected = info;

        public void OnPacketReceived(
            ulong senderId,
            byte[] packetBytes,
            NetTransferMode mode,
            int channel) =>
            Packets.Add((senderId, packetBytes, mode, channel));
    }

    private sealed class FakeHostTransport : IHostTransport
    {
        public FakeHostTransport(
            HostTransportType type,
            ulong netId,
            IEnumerable<ulong> connectedPeerIds)
        {
            Type = type;
            NetId = netId;
            ConnectedPeerIds = connectedPeerIds.ToArray();
        }

        public HostTransportType Type { get; }
        public IEnumerable<ulong> ConnectedPeerIds { get; }
        public bool IsConnected { get; set; } = true;
        public ulong NetId { get; }
        public List<(ulong PeerId, byte[] Bytes, int Length, NetTransferMode Mode, int Channel)> Sent { get; } = [];
        public List<(byte[] Bytes, int Length, NetTransferMode Mode, int Channel)> Broadcasts { get; } = [];

        public string? GetRawLobbyIdentifier() => "12345";

        public void Update()
        {
        }

        public void SetHostIsClosed(bool isClosed)
        {
        }

        public void SendMessageToClient(
            ulong peerId,
            byte[] bytes,
            int length,
            NetTransferMode mode,
            int channel = 0) =>
            Sent.Add((peerId, bytes, length, mode, channel));

        public void SendMessageToAll(
            byte[] bytes,
            int length,
            NetTransferMode mode,
            int channel = 0) =>
            Broadcasts.Add((bytes, length, mode, channel));

        public void DisconnectClient(ulong peerId, NetError reason, bool now = false)
        {
        }

        public void StopHost(NetError reason, bool now = false)
        {
        }
    }
}

using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Entities.Multiplayer;
using MegaCrit.Sts2.Core.Multiplayer.Transport;
using Sts2Crossplay.EchoTest.Signaling;
using Sts2Crossplay.Transport.Multiplayer;
using Xunit;

namespace Sts2Crossplay.Transport.Tests;

public sealed class CompositeStartFlowTests
{
    [Fact]
    public async Task StartAsync_starts_steam_then_webrtc_and_returns_composite_host()
    {
        var handler = new RecordingHostHandler();
        using var lobby = new InMemoryLobbyDataAdapter(new InMemoryLobbyState(777), 111);
        var steam = new FakeHostTransport(HostTransportType.Steam, 111, []);
        var webRtc = new FakeWebRtcHostTransport(222);
        var lobbyFactoryCalled = false;

        var (host, error) = await CompositeNetHostFactory.StartAsync(
            handler,
            maxClients: 4,
            lobbyFactory: lobbyId =>
            {
                lobbyFactoryCalled = true;
                Assert.Equal(777UL, lobbyId);
                return lobby;
            },
            peerFactory: new ThrowingPeerConnectionFactory(),
            CancellationToken.None,
            startSteamHost: (_, maxClients) =>
            {
                Assert.Equal(4, maxClients);
                return Task.FromResult<(StartedSteamHost?, NetErrorInfo?)>(
                    (new StartedSteamHost(steam, 777), null));
            },
            webRtcFactory: (_, webRtcLobby, _) =>
            {
                Assert.Same(lobby, webRtcLobby);
                return webRtc;
            });

        Assert.Null(error);
        Assert.NotNull(host);
        Assert.True(lobbyFactoryCalled);
        Assert.Equal(1, webRtc.StartCount);
        Assert.Equal(111UL, host.NetId);
        Assert.Equal("777", host.GetRawLobbyIdentifier());
    }

    [Fact]
    public async Task StartAsync_returns_steam_error_without_starting_webrtc()
    {
        var handler = new RecordingHostHandler();
        var expected = new NetErrorInfo(NetError.FailedToHost, selfInitiated: true);
        var lobbyFactoryCalled = false;

        var (host, error) = await CompositeNetHostFactory.StartAsync(
            handler,
            maxClients: 4,
            lobbyFactory: _ =>
            {
                lobbyFactoryCalled = true;
                throw new InvalidOperationException("Lobby factory should not be called.");
            },
            peerFactory: new ThrowingPeerConnectionFactory(),
            CancellationToken.None,
            startSteamHost: (_, _) =>
                Task.FromResult<(StartedSteamHost?, NetErrorInfo?)>((null, expected)),
            webRtcFactory: (_, _, _) =>
                throw new InvalidOperationException("WebRTC host should not be created."));

        Assert.Null(host);
        Assert.Equal(expected.GetReason(), error?.GetReason());
        Assert.False(lobbyFactoryCalled);
    }

    [Fact]
    public async Task StartAsync_stops_steam_when_webrtc_start_fails()
    {
        var handler = new RecordingHostHandler();
        using var lobby = new InMemoryLobbyDataAdapter(new InMemoryLobbyState(777), 111);
        var steam = new FakeHostTransport(HostTransportType.Steam, 111, []);
        var webRtc = new FakeWebRtcHostTransport(222)
        {
            StartError = new NetErrorInfo(NetError.InternalError, selfInitiated: false),
        };

        var (host, error) = await CompositeNetHostFactory.StartAsync(
            handler,
            maxClients: 4,
            lobbyFactory: _ => lobby,
            peerFactory: new ThrowingPeerConnectionFactory(),
            CancellationToken.None,
            startSteamHost: (_, _) =>
                Task.FromResult<(StartedSteamHost?, NetErrorInfo?)>(
                    (new StartedSteamHost(steam, 777), null)),
            webRtcFactory: (_, _, _) => webRtc);

        Assert.Null(host);
        Assert.Equal(NetError.InternalError, error?.GetReason());
        Assert.Single(steam.Stops);
        Assert.Equal(NetError.InternalError, steam.Stops[0].Reason);
        Assert.True(steam.Stops[0].Now);
    }

    [Fact]
    public async Task StartAsync_stops_steam_when_lobby_adapter_creation_fails()
    {
        var handler = new RecordingHostHandler();
        var steam = new FakeHostTransport(HostTransportType.Steam, 111, []);

        var (host, error) = await CompositeNetHostFactory.StartAsync(
            handler,
            maxClients: 4,
            lobbyFactory: _ => throw new InvalidOperationException("adapter failed"),
            peerFactory: new ThrowingPeerConnectionFactory(),
            CancellationToken.None,
            startSteamHost: (_, _) =>
                Task.FromResult<(StartedSteamHost?, NetErrorInfo?)>(
                    (new StartedSteamHost(steam, 777), null)),
            webRtcFactory: (_, _, _) =>
                throw new InvalidOperationException("WebRTC host should not be created."));

        Assert.Null(host);
        Assert.Equal(NetError.InternalError, error?.GetReason());
        Assert.Single(steam.Stops);
        Assert.Equal(NetError.InternalError, steam.Stops[0].Reason);
        Assert.True(steam.Stops[0].Now);
    }

    private sealed class RecordingHostHandler : INetHostHandler
    {
        public void OnPeerConnected(ulong peerId)
        {
        }

        public void OnPeerDisconnected(ulong peerId, NetErrorInfo info)
        {
        }

        public void OnDisconnected(NetErrorInfo info)
        {
        }

        public void OnPacketReceived(
            ulong senderId,
            byte[] packetBytes,
            NetTransferMode mode,
            int channel)
        {
        }
    }

    private sealed class FakeWebRtcHostTransport : IWebRtcHostTransport
    {
        public FakeWebRtcHostTransport(ulong netId)
        {
            NetId = netId;
        }

        public HostTransportType Type => HostTransportType.WebRtc;
        public IEnumerable<ulong> ConnectedPeerIds => [];
        public bool IsConnected { get; private set; }
        public ulong NetId { get; }
        public int StartCount { get; private set; }
        public NetErrorInfo? StartError { get; init; }

        public Task<NetErrorInfo?> StartHostAsync(CancellationToken cancellationToken)
        {
            StartCount++;
            IsConnected = StartError is null;
            return Task.FromResult(StartError);
        }

        public string? GetRawLobbyIdentifier() => null;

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
            int channel = 0)
        {
        }

        public void SendMessageToAll(
            byte[] bytes,
            int length,
            NetTransferMode mode,
            int channel = 0)
        {
        }

        public void DisconnectClient(ulong peerId, NetError reason, bool now = false)
        {
        }

        public void StopHost(NetError reason, bool now = false)
        {
        }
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
            ConnectedPeerIds = connectedPeerIds;
        }

        public HostTransportType Type { get; }
        public IEnumerable<ulong> ConnectedPeerIds { get; }
        public bool IsConnected { get; private set; } = true;
        public ulong NetId { get; }
        public List<(NetError Reason, bool Now)> Stops { get; } = [];

        public string? GetRawLobbyIdentifier() => "777";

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
            int channel = 0)
        {
        }

        public void SendMessageToAll(
            byte[] bytes,
            int length,
            NetTransferMode mode,
            int channel = 0)
        {
        }

        public void DisconnectClient(ulong peerId, NetError reason, bool now = false)
        {
        }

        public void StopHost(NetError reason, bool now = false)
        {
            IsConnected = false;
            Stops.Add((reason, now));
        }
    }

    private sealed class ThrowingPeerConnectionFactory : IPeerConnectionFactory
    {
        public IPeerConnection CreatePeerConnection(ulong localSteamId, ulong remoteSteamId, bool isHost) =>
            throw new InvalidOperationException("Peer factory should not be used by composite start tests.");
    }
}

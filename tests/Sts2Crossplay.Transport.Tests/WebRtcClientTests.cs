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

public sealed class WebRtcClientTests
{
    [Fact]
    public async Task ConnectToLobbyAsync_sets_caps_opens_channel_and_notifies_handler()
    {
        using var fixture = new WebRtcClientFixture();

        var client = await fixture.ConnectClientAsync();

        Assert.True(client.IsConnected);
        Assert.Equal(222UL, client.NetId);
        Assert.Equal(111UL, client.HostNetId);
        Assert.Equal("webrtc", fixture.ClientLobby.GetLobbyMemberData(222, LobbyDataSchema.CapsKey));
        Assert.Equal(1, fixture.Handler.ConnectedCount);
    }

    [Fact]
    public async Task ConnectToLobbyAsync_can_advertise_mobile_peer_marker()
    {
        using var fixture = new WebRtcClientFixture();

        await fixture.ConnectMobileClientAsync();

        Assert.Equal(
            "webrtc-mobile",
            fixture.ClientLobby.GetLobbyMemberData(222, LobbyDataSchema.CapsKey));
        Assert.Equal(
            "mobile",
            fixture.ClientLobby.GetLobbyMemberData(222, LobbyDataSchema.PlatformKey));
    }

    [Fact]
    public async Task SendMessageToHost_sends_exactly_length_bytes()
    {
        using var fixture = new WebRtcClientFixture();
        var client = await fixture.ConnectClientAsync();
        var received = new List<byte[]>();
        fixture.HostChannel.MessageReceived += received.Add;

        client.SendMessageToHost([1, 2, 3, 4], 2, NetTransferMode.Reliable, 0);

        var packet = Assert.Single(received);
        Assert.Equal([1, 2], packet);
    }

    [Fact]
    public async Task Inbound_channel_bytes_are_forwarded_to_client_handler()
    {
        using var fixture = new WebRtcClientFixture();
        await fixture.ConnectClientAsync();

        fixture.HostChannel.Send([7, 8, 9]);

        var packet = Assert.Single(fixture.Handler.Packets);
        Assert.Equal(111UL, packet.SenderId);
        Assert.Equal([7, 8, 9], packet.Bytes);
        Assert.Equal(NetTransferMode.Reliable, packet.Mode);
        Assert.Equal(0, packet.Channel);
    }

    [Fact]
    public async Task GetRawLobbyIdentifier_returns_lobby_id()
    {
        using var fixture = new WebRtcClientFixture();
        var client = await fixture.ConnectClientAsync();

        Assert.Equal("777", client.GetRawLobbyIdentifier());
    }

    private sealed class WebRtcClientFixture : IDisposable
    {
        private readonly InMemoryLobbyState _lobby = new(777);
        private readonly FakePeerConnectionFactory _peerFactory = new();
        private readonly LobbySignalingChannel _hostSignaling;
        private readonly Task<IDataChannel> _hostChannelTask;

        public WebRtcClientFixture()
        {
            HostLobby = new InMemoryLobbyDataAdapter(_lobby, 111);
            ClientLobby = new InMemoryLobbyDataAdapter(_lobby, 222);
            HostLobby.SetLobbyData(LobbyDataSchema.HostIdKey, "111");
            _hostSignaling = new LobbySignalingChannel(HostLobby, _peerFactory, 222);
            _hostChannelTask = _hostSignaling.ConnectAsHostAsync(CancellationToken.None);
        }

        public InMemoryLobbyDataAdapter HostLobby { get; }
        public InMemoryLobbyDataAdapter ClientLobby { get; }
        public RecordingClientHandler Handler { get; } = new();
        public IDataChannel HostChannel { get; private set; } = null!;

        public async Task<WebRtcClient> ConnectClientAsync()
        {
            var client = new WebRtcClient(Handler, ClientLobby, _peerFactory);
            var error = await client.ConnectToLobbyAsync(CancellationToken.None);
            HostChannel = await _hostChannelTask;
            Assert.Null(error);
            return client;
        }

        public async Task<WebRtcClient> ConnectMobileClientAsync()
        {
            var client = new WebRtcClient(
                Handler,
                ClientLobby,
                _peerFactory,
                memberCaps: LobbyDataSchema.MobileWebRtcCaps,
                memberPlatform: LobbyDataSchema.MobilePlatform);
            var error = await client.ConnectToLobbyAsync(CancellationToken.None);
            HostChannel = await _hostChannelTask;
            Assert.Null(error);
            return client;
        }

        public void Dispose()
        {
            _hostSignaling.Dispose();
            HostLobby.Dispose();
            ClientLobby.Dispose();
        }
    }

    private sealed class RecordingClientHandler : INetClientHandler
    {
        public int ConnectedCount { get; private set; }
        public List<NetErrorInfo> Disconnected { get; } = [];
        public List<(ulong SenderId, byte[] Bytes, NetTransferMode Mode, int Channel)> Packets { get; } = [];

        public void OnConnectedToHost() => ConnectedCount++;

        public void OnDisconnectedFromHost(ulong hostNetId, NetErrorInfo info) =>
            Disconnected.Add(info);

        public void OnPacketReceived(
            ulong senderId,
            byte[] packetBytes,
            NetTransferMode mode,
            int channel) =>
            Packets.Add((senderId, packetBytes, mode, channel));
    }

    private sealed class FakePeerConnectionFactory : IPeerConnectionFactory
    {
        private FakeDataChannel? _hostChannel;
        private FakeDataChannel? _clientChannel;

        public IPeerConnection CreatePeerConnection(ulong localSteamId, ulong remoteSteamId, bool isHost) =>
            new FakePeerConnection(this, localSteamId, remoteSteamId, isHost);

        internal FakeDataChannel HostChannel()
        {
            _hostChannel ??= new FakeDataChannel();
            PairChannels();
            return _hostChannel;
        }

        internal FakeDataChannel ClientChannel()
        {
            _clientChannel ??= new FakeDataChannel();
            PairChannels();
            return _clientChannel;
        }

        private void PairChannels()
        {
            if (_hostChannel is null || _clientChannel is null) return;
            _hostChannel.Peer = _clientChannel;
            _clientChannel.Peer = _hostChannel;
        }
    }

    private sealed class FakePeerConnection : IPeerConnection
    {
        private readonly FakePeerConnectionFactory _factory;
        private readonly ulong _local;
        private readonly ulong _remote;
        private readonly bool _host;
        private readonly TaskCompletionSource<IDataChannel> _open =
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        public FakePeerConnection(
            FakePeerConnectionFactory factory,
            ulong local,
            ulong remote,
            bool host)
        {
            _factory = factory;
            _local = local;
            _remote = remote;
            _host = host;
        }

        public event Action<string, string>? LocalDescription;
        public event Action<string, string>? LocalCandidate;

        public IDataChannel? CreateDataChannel(string label) => _factory.HostChannel();

        public Task<IDataChannel> WaitForOpenAsync(CancellationToken cancellationToken) =>
            _open.Task.WaitAsync(cancellationToken);

        public void SetLocalDescription(string type)
        {
            if (type != "offer")
            {
                throw new InvalidOperationException("Fake peer expects host offer creation only.");
            }

            LocalDescription?.Invoke($"offer-sdp-{_local}-to-{_remote}", "offer");
            LocalCandidate?.Invoke("candidate-host", "0");
        }

        public void SetRemoteDescription(string sdp, string type)
        {
            if (_host && type == "answer")
            {
                _open.TrySetResult(_factory.HostChannel());
                return;
            }

            if (!_host && type == "offer")
            {
                LocalDescription?.Invoke($"answer-sdp-{_local}-to-{_remote}", "answer");
                LocalCandidate?.Invoke("candidate-client", "0");
                _open.TrySetResult(_factory.ClientChannel());
            }
        }

        public void AddRemoteCandidate(string candidate, string mid)
        {
        }

        public void Dispose()
        {
        }
    }

    private sealed class FakeDataChannel : IDataChannel
    {
        private readonly object _lock = new();
        private readonly Queue<byte[]> _pending = new();
        private Action<byte[]>? _messageReceived;

        public FakeDataChannel? Peer { get; set; }

        public event Action<byte[]>? MessageReceived
        {
            add
            {
                lock (_lock)
                {
                    _messageReceived += value;
                    while (_pending.Count > 0)
                    {
                        _messageReceived?.Invoke(_pending.Dequeue());
                    }
                }
            }
            remove
            {
                lock (_lock)
                {
                    _messageReceived -= value;
                }
            }
        }

        public void Send(byte[] bytes) => Peer?.Receive(bytes);

        public void Dispose()
        {
        }

        private void Receive(byte[] bytes)
        {
            lock (_lock)
            {
                if (_messageReceived is null)
                {
                    _pending.Enqueue(bytes);
                    return;
                }

                _messageReceived.Invoke(bytes);
            }
        }
    }
}

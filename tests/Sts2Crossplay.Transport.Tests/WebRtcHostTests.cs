using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Entities.Multiplayer;
using MegaCrit.Sts2.Core.Multiplayer.Transport;
using Sts2Crossplay.EchoTest.Signaling;
using Sts2Crossplay.Transport.Multiplayer;
using Xunit;

namespace Sts2Crossplay.Transport.Tests;

public sealed class WebRtcHostTests
{
    [Fact]
    public async Task StartHostAsync_publishes_lobby_and_member_capabilities()
    {
        using var fixture = new WebRtcHostFixture();

        var error = await fixture.Host.StartHostAsync(CancellationToken.None);

        Assert.Null(error);
        Assert.Equal(LobbyDataSchema.ModVersion, fixture.HostLobby.GetLobbyData(LobbyDataSchema.ModVersionKey));
        Assert.Equal("steam,webrtc", fixture.HostLobby.GetLobbyData(LobbyDataSchema.CapsKey));
        Assert.Equal("111", fixture.HostLobby.GetLobbyData(LobbyDataSchema.HostIdKey));
        Assert.Equal(LobbyDataSchema.SignalingProtocol, fixture.HostLobby.GetLobbyData(LobbyDataSchema.SignalingProtocolKey));
        Assert.Equal("steam,webrtc", fixture.HostLobby.GetLobbyMemberData(111, LobbyDataSchema.CapsKey));
    }

    [Fact]
    public async Task Member_without_webrtc_capability_is_ignored()
    {
        using var fixture = new WebRtcHostFixture();
        await fixture.Host.StartHostAsync(CancellationToken.None);
        using var clientLobby = fixture.CreateClientLobby(222);
        clientLobby.SetLobbyMemberData(LobbyDataSchema.CapsKey, "steam");

        await Task.Delay(25);

        Assert.Empty(fixture.Host.ConnectedPeerIds);
        Assert.Empty(fixture.Handler.Connected);
    }

    [Fact]
    public async Task Member_with_webrtc_capability_opens_channel_and_notifies_handler()
    {
        using var fixture = new WebRtcHostFixture();

        await fixture.ConnectClientAsync(222);

        Assert.Equal([222UL], fixture.Host.ConnectedPeerIds.ToArray());
        Assert.Equal([222UL], fixture.Handler.Connected);
    }

    [Fact]
    public async Task SendMessageToClient_sends_exactly_length_bytes()
    {
        using var fixture = new WebRtcHostFixture();
        var clientChannel = await fixture.ConnectClientAsync(222);
        var received = new List<byte[]>();
        clientChannel.MessageReceived += received.Add;

        fixture.Host.SendMessageToClient(222, [1, 2, 3, 4], 2, NetTransferMode.Reliable, 0);

        var packet = Assert.Single(received);
        Assert.Equal([1, 2], packet);
    }

    [Fact]
    public async Task Inbound_channel_bytes_are_forwarded_to_host_handler()
    {
        using var fixture = new WebRtcHostFixture();
        var clientChannel = await fixture.ConnectClientAsync(222);

        clientChannel.Send([8, 9]);

        var packet = Assert.Single(fixture.Handler.Packets);
        Assert.Equal(222UL, packet.SenderId);
        Assert.Equal([8, 9], packet.Bytes);
        Assert.Equal(NetTransferMode.Reliable, packet.Mode);
        Assert.Equal(0, packet.Channel);
    }

    [Fact]
    public async Task StopHost_disconnects_connections_and_notifies_once()
    {
        using var fixture = new WebRtcHostFixture();
        await fixture.ConnectClientAsync(222);

        fixture.Host.StopHost(NetError.Quit);
        fixture.Host.StopHost(NetError.Quit);

        Assert.Empty(fixture.Host.ConnectedPeerIds);
        Assert.False(fixture.Host.IsConnected);
        Assert.Single(fixture.Handler.HostDisconnected);
    }

    private sealed class WebRtcHostFixture : IDisposable
    {
        private readonly InMemoryLobbyState _lobby = new(777);
        private readonly FakePeerConnectionFactory _peerFactory = new();
        private readonly List<IDisposable> _disposables = [];

        public WebRtcHostFixture()
        {
            HostLobby = new InMemoryLobbyDataAdapter(_lobby, 111);
            Host = new WebRtcHost(Handler, HostLobby, _peerFactory);
        }

        public InMemoryLobbyDataAdapter HostLobby { get; }
        public RecordingHostHandler Handler { get; } = new();
        public WebRtcHost Host { get; }

        public InMemoryLobbyDataAdapter CreateClientLobby(ulong clientId)
        {
            var lobby = new InMemoryLobbyDataAdapter(_lobby, clientId);
            _disposables.Add(lobby);
            return lobby;
        }

        public async Task<IDataChannel> ConnectClientAsync(ulong clientId)
        {
            await Host.StartHostAsync(CancellationToken.None);
            var clientLobby = CreateClientLobby(clientId);
            clientLobby.SetLobbyMemberData(LobbyDataSchema.CapsKey, "webrtc");
            var clientSignaling = new LobbySignalingChannel(clientLobby, _peerFactory, 111);
            _disposables.Add(clientSignaling);

            var clientChannel = await clientSignaling.ConnectAsClientAsync(CancellationToken.None);
            await WaitUntilAsync(() => Handler.Connected.Contains(clientId));
            return clientChannel;
        }

        public void Dispose()
        {
            Host.StopHost(NetError.Quit);
            foreach (var disposable in _disposables)
            {
                disposable.Dispose();
            }

            HostLobby.Dispose();
        }

        private static async Task WaitUntilAsync(Func<bool> condition)
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(1));
            while (!condition())
            {
                await Task.Delay(10, timeout.Token);
            }
        }
    }

    private sealed class RecordingHostHandler : INetHostHandler
    {
        public List<ulong> Connected { get; } = [];
        public List<ulong> Disconnected { get; } = [];
        public List<NetErrorInfo> HostDisconnected { get; } = [];
        public List<(ulong SenderId, byte[] Bytes, NetTransferMode Mode, int Channel)> Packets { get; } = [];

        public void OnPeerConnected(ulong peerId) => Connected.Add(peerId);

        public void OnPeerDisconnected(ulong peerId, NetErrorInfo info) =>
            Disconnected.Add(peerId);

        public void OnDisconnected(NetErrorInfo info) => HostDisconnected.Add(info);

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

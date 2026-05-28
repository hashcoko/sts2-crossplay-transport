using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Entities.Multiplayer;
using MegaCrit.Sts2.Core.Multiplayer.Transport;
using Sts2Crossplay.EchoTest.Signaling;

namespace Sts2Crossplay.Transport.Multiplayer;

public sealed class WebRtcHost : NetHost, IWebRtcHostTransport
{
    private readonly ILobbyDataAdapter _lobby;
    private readonly IPeerConnectionFactory _peerFactory;
    private readonly Dictionary<ulong, WebRtcConnection> _connections = new();
    private readonly Dictionary<ulong, LobbySignalingChannel> _signalings = new();
    private readonly HashSet<ulong> _pendingPeers = new();
    private readonly object _lock = new();
    private bool _closed;
    private bool _connected;

    public WebRtcHost(
        INetHostHandler handler,
        ILobbyDataAdapter lobby,
        IPeerConnectionFactory peerFactory)
        : base(handler)
    {
        _lobby = lobby;
        _peerFactory = peerFactory;
    }

    public HostTransportType Type => HostTransportType.WebRtc;

    public override IEnumerable<ulong> ConnectedPeerIds
    {
        get
        {
            lock (_lock)
            {
                return _connections.Keys.ToArray();
            }
        }
    }

    public override bool IsConnected => _connected;

    public override ulong NetId => _lobby.LocalSteamId;

    public Task<NetErrorInfo?> StartHostAsync(CancellationToken cancellationToken)
    {
        _lobby.SetLobbyData(LobbyDataSchema.ModVersionKey, LobbyDataSchema.ModVersion);
        _lobby.SetLobbyData(LobbyDataSchema.CapsKey, LobbyDataSchema.SteamWebRtcCaps);
        _lobby.SetLobbyData(
            LobbyDataSchema.HostIdKey,
            NetId.ToString(CultureInfo.InvariantCulture));
        _lobby.SetLobbyData(LobbyDataSchema.SignalingProtocolKey, LobbyDataSchema.SignalingProtocol);
        _lobby.SetLobbyMemberData(LobbyDataSchema.CapsKey, LobbyDataSchema.SteamWebRtcCaps);
        _lobby.MemberJoined += OnMemberJoined;
        _lobby.LobbyDataUpdated += OnLobbyDataUpdated;
        _closed = false;
        _connected = true;
        return Task.FromResult<NetErrorInfo?>(null);
    }

    public override void Update()
    {
    }

    public override void SetHostIsClosed(bool isClosed)
    {
        _closed = isClosed;
    }

    public override void SendMessageToClient(
        ulong peerId,
        byte[] bytes,
        int length,
        NetTransferMode mode,
        int channel = 0)
    {
        WebRtcConnection connection;
        lock (_lock)
        {
            if (!_connections.TryGetValue(peerId, out connection!))
            {
                throw new InvalidOperationException($"No WebRTC connection registered for peer {peerId}.");
            }
        }

        connection.Send(bytes, length);
    }

    public override void SendMessageToAll(
        byte[] bytes,
        int length,
        NetTransferMode mode,
        int channel = 0)
    {
        WebRtcConnection[] connections;
        lock (_lock)
        {
            connections = _connections.Values.ToArray();
        }

        foreach (var connection in connections)
        {
            connection.Send(bytes, length);
        }
    }

    public override void DisconnectClient(ulong peerId, NetError reason, bool now = false)
    {
        var removed = RemoveConnection(peerId);
        if (removed is null) return;

        removed.Value.Connection.Dispose();
        removed.Value.Signaling.Dispose();
        _handler.OnPeerDisconnected(
            peerId,
            new NetErrorInfo(reason, selfInitiated: true));
    }

    public override void StopHost(NetError reason, bool now = false)
    {
        if (!_connected) return;

        _connected = false;
        _closed = true;
        _lobby.MemberJoined -= OnMemberJoined;
        _lobby.LobbyDataUpdated -= OnLobbyDataUpdated;

        WebRtcConnection[] connections;
        LobbySignalingChannel[] signalings;
        lock (_lock)
        {
            connections = _connections.Values.ToArray();
            signalings = _signalings.Values.ToArray();
            _connections.Clear();
            _signalings.Clear();
            _pendingPeers.Clear();
        }

        foreach (var connection in connections)
        {
            connection.Dispose();
        }

        foreach (var signaling in signalings)
        {
            signaling.Dispose();
        }

        _handler.OnDisconnected(new NetErrorInfo(reason, selfInitiated: true));
    }

    public override string? GetRawLobbyIdentifier() =>
        _lobby.LobbyId.ToString(CultureInfo.InvariantCulture);

    private void OnMemberJoined(ulong memberId) =>
        TryStartAccept(memberId);

    private void OnLobbyDataUpdated(ulong memberId, string key, string value)
    {
        if (key == LobbyDataSchema.CapsKey && HasWebRtcCapability(value))
        {
            TryStartAccept(memberId);
        }
    }

    private void TryStartAccept(ulong peerId)
    {
        if (!TryReservePeer(peerId))
        {
            return;
        }

        _ = AcceptPeerAsync(peerId, CancellationToken.None);
    }

    private bool TryReservePeer(ulong peerId)
    {
        if (_closed || peerId == NetId)
        {
            return false;
        }

        var caps = _lobby.GetLobbyMemberData(peerId, LobbyDataSchema.CapsKey);
        if (!HasWebRtcCapability(caps))
        {
            return false;
        }

        lock (_lock)
        {
            if (_connections.ContainsKey(peerId) || _pendingPeers.Contains(peerId))
            {
                return false;
            }

            _pendingPeers.Add(peerId);
            return true;
        }
    }

    private async Task AcceptPeerAsync(ulong peerId, CancellationToken cancellationToken)
    {
        var signaling = new LobbySignalingChannel(_lobby, _peerFactory, peerId);
        try
        {
            var data = await signaling.ConnectAsHostAsync(cancellationToken);
            var connection = new WebRtcConnection(peerId, data);
            connection.MessageReceived += (_, bytes) =>
                _handler.OnPacketReceived(peerId, bytes, NetTransferMode.Reliable, 0);
            connection.Start();

            lock (_lock)
            {
                _pendingPeers.Remove(peerId);
                if (_closed)
                {
                    connection.Dispose();
                    signaling.Dispose();
                    return;
                }

                _connections[peerId] = connection;
                _signalings[peerId] = signaling;
            }

            _handler.OnPeerConnected(peerId);
        }
        catch
        {
            lock (_lock)
            {
                _pendingPeers.Remove(peerId);
            }

            signaling.Dispose();
            throw;
        }
    }

    private (WebRtcConnection Connection, LobbySignalingChannel Signaling)? RemoveConnection(ulong peerId)
    {
        lock (_lock)
        {
            if (!_connections.Remove(peerId, out var connection))
            {
                return null;
            }

            _signalings.Remove(peerId, out var signaling);
            return signaling is null ? null : (connection, signaling);
        }
    }

    private static bool HasWebRtcCapability(string? caps)
    {
        if (caps is null) return false;
        return caps.Split(',')
            .Any(cap => string.Equals(cap.Trim(), "webrtc", StringComparison.OrdinalIgnoreCase));
    }
}

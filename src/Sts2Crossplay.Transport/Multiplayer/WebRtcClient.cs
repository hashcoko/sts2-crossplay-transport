using System;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Entities.Multiplayer;
using MegaCrit.Sts2.Core.Multiplayer.Transport;
using Sts2Crossplay.EchoTest.Signaling;

namespace Sts2Crossplay.Transport.Multiplayer;

public sealed class WebRtcClient : NetClient
{
    private readonly ILobbyDataAdapter _lobby;
    private readonly IPeerConnectionFactory _peerFactory;
    private readonly string _memberCaps;
    private readonly string? _memberPlatform;
    private WebRtcConnection? _connection;
    private LobbySignalingChannel? _signaling;
    private ulong _hostNetId;
    private bool _connected;

    public WebRtcClient(
        INetClientHandler handler,
        ILobbyDataAdapter lobby,
        IPeerConnectionFactory peerFactory,
        string memberCaps = LobbyDataSchema.WebRtcCaps,
        string? memberPlatform = null)
        : base(handler)
    {
        _lobby = lobby;
        _peerFactory = peerFactory;
        _memberCaps = memberCaps;
        _memberPlatform = memberPlatform;
    }

    public override bool IsConnected => _connected;

    public override ulong NetId => _lobby.LocalSteamId;

    public override ulong HostNetId => _hostNetId;

    public async Task<NetErrorInfo?> ConnectToLobbyAsync(CancellationToken cancellationToken)
    {
        var hostIdValue = _lobby.GetLobbyData(LobbyDataSchema.HostIdKey);
        if (!ulong.TryParse(hostIdValue, out var hostId))
        {
            return new NetErrorInfo(NetError.InvalidJoin, selfInitiated: false);
        }

        _hostNetId = hostId;
        _lobby.SetLobbyMemberData(LobbyDataSchema.CapsKey, _memberCaps);
        if (!string.IsNullOrWhiteSpace(_memberPlatform))
        {
            _lobby.SetLobbyMemberData(LobbyDataSchema.PlatformKey, _memberPlatform);
        }
        _signaling = new LobbySignalingChannel(_lobby, _peerFactory, hostId);

        var data = await _signaling.ConnectAsClientAsync(cancellationToken);
        _connection = new WebRtcConnection(hostId, data);
        _connection.MessageReceived += (_, bytes) =>
            _handler.OnPacketReceived(hostId, bytes, NetTransferMode.Reliable, 0);
        _connection.Start();
        _connected = true;
        _handler.OnConnectedToHost();
        return null;
    }

    public override void Update()
    {
    }

    public override void SendMessageToHost(
        byte[] bytes,
        int length,
        NetTransferMode mode,
        int channel = 0)
    {
        if (_connection is null)
        {
            throw new InvalidOperationException("WebRTC client is not connected.");
        }

        _connection.Send(bytes, length);
    }

    public override void DisconnectFromHost(NetError reason, bool now = false)
    {
        if (!_connected) return;

        _connected = false;
        _connection?.Dispose();
        _signaling?.Dispose();
        _handler.OnDisconnectedFromHost(
            HostNetId,
            new NetErrorInfo(reason, selfInitiated: true));
    }

    public override string? GetRawLobbyIdentifier() =>
        _lobby.LobbyId.ToString(CultureInfo.InvariantCulture);
}

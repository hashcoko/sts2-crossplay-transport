using System;
using System.Threading;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Entities.Multiplayer;
using MegaCrit.Sts2.Core.Multiplayer;
using MegaCrit.Sts2.Core.Multiplayer.Connection;
using MegaCrit.Sts2.Core.Platform;
using Sts2Crossplay.EchoTest.Signaling;

namespace Sts2Crossplay.Transport.Multiplayer;

public sealed class WebRtcClientConnectionInitializer : IClientConnectionInitializer
{
    private readonly Func<ILobbyDataAdapter> _lobbyFactory;
    private readonly IPeerConnectionFactory _peerFactory;
    private readonly string _memberCaps;
    private readonly string? _memberPlatform;

    public WebRtcClientConnectionInitializer(
        Func<ILobbyDataAdapter> lobbyFactory,
        IPeerConnectionFactory peerFactory,
        string memberCaps = LobbyDataSchema.WebRtcCaps,
        string? memberPlatform = null)
    {
        _lobbyFactory = lobbyFactory;
        _peerFactory = peerFactory;
        _memberCaps = memberCaps;
        _memberPlatform = memberPlatform;
    }

    public Task<NetErrorInfo?> Connect(
        NetClientGameService gameService,
        CancellationToken cancelToken = default)
    {
        var client = new WebRtcClient(
            gameService,
            _lobbyFactory(),
            _peerFactory,
            _memberCaps,
            _memberPlatform);
        gameService.Initialize(client, PlatformType.Steam);
        return client.ConnectToLobbyAsync(cancelToken);
    }
}

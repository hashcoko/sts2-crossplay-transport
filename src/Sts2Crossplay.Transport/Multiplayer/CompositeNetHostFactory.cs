using System;
using System.Threading;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Entities.Multiplayer;
using MegaCrit.Sts2.Core.Multiplayer.Transport;
using MegaCrit.Sts2.Core.Multiplayer.Transport.Steam;
using Sts2Crossplay.EchoTest.Signaling;

namespace Sts2Crossplay.Transport.Multiplayer;

public static class CompositeNetHostFactory
{
    public static Task<(CompositeNetHost? Host, NetErrorInfo? Error)> StartAsync(
        INetHostHandler handler,
        int maxClients,
        Func<ulong, ILobbyDataAdapter> lobbyFactory,
        IPeerConnectionFactory peerFactory,
        CancellationToken cancellationToken) =>
        StartAsync(
            handler,
            maxClients,
            lobbyFactory,
            peerFactory,
            cancellationToken,
            StartSteamHostAsync,
            static (hostHandler, lobby, factory) => new WebRtcHost(hostHandler, lobby, factory));

    internal static async Task<(CompositeNetHost? Host, NetErrorInfo? Error)> StartAsync(
        INetHostHandler handler,
        int maxClients,
        Func<ulong, ILobbyDataAdapter> lobbyFactory,
        IPeerConnectionFactory peerFactory,
        CancellationToken cancellationToken,
        Func<INetHostHandler, int, Task<(StartedSteamHost? Host, NetErrorInfo? Error)>> startSteamHost,
        Func<INetHostHandler, ILobbyDataAdapter, IPeerConnectionFactory, IWebRtcHostTransport> webRtcFactory)
    {
        var (startedSteamHost, steamError) = await startSteamHost(handler, maxClients);
        if (steamError is not null)
        {
            return (null, steamError);
        }

        if (startedSteamHost is null)
        {
            throw new InvalidOperationException("Steam host starter returned no host and no error.");
        }

        try
        {
            var webRtcHost = webRtcFactory(
                handler,
                lobbyFactory(startedSteamHost.LobbyId),
                peerFactory);
            var webRtcError = await webRtcHost.StartHostAsync(cancellationToken);
            if (webRtcError is not null)
            {
                startedSteamHost.Transport.StopHost(NetError.InternalError, now: true);
                return (null, webRtcError);
            }

            return (
                new CompositeNetHost(handler, startedSteamHost.Transport, webRtcHost),
                null);
        }
        catch
        {
            startedSteamHost.Transport.StopHost(NetError.InternalError, now: true);
            return (
                null,
                new NetErrorInfo(NetError.InternalError, selfInitiated: false));
        }
    }

    private static async Task<(StartedSteamHost? Host, NetErrorInfo? Error)> StartSteamHostAsync(
        INetHostHandler handler,
        int maxClients)
    {
        var steamHost = new SteamHost(handler);
        var steamError = await steamHost.StartHost(maxClients);
        if (steamError is not null)
        {
            return (null, steamError);
        }

        var lobbyId = steamHost.LobbyId?.m_SteamID
            ?? throw new InvalidOperationException(
                "SteamHost did not expose a lobby id after StartHost.");
        return (new StartedSteamHost(new SteamHostTransport(steamHost), lobbyId), null);
    }
}

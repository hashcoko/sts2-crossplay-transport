using System;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using HarmonyLib;
using MegaCrit.Sts2.Core.Entities.Multiplayer;
using MegaCrit.Sts2.Core.Multiplayer;
using MegaCrit.Sts2.Core.Multiplayer.Connection;
using MegaCrit.Sts2.Core.Multiplayer.Game.Lobby;
using MegaCrit.Sts2.Core.Multiplayer.Transport;
using MegaCrit.Sts2.Core.Nodes.Multiplayer;
using MegaCrit.Sts2.Core.Platform;
using Sts2Crossplay.EchoTest.Signaling;
using Sts2Crossplay.EchoTest.Steam;
using Sts2Crossplay.Transport.Multiplayer;

namespace Sts2Crossplay.Transport.Patches;

public static class CompositeHostPatcher
{
    private static readonly FieldInfo NetHostField =
        typeof(NetHostGameService).GetField("_netHost", BindingFlags.Instance | BindingFlags.NonPublic)
        ?? throw new InvalidOperationException("NetHostGameService._netHost field was not found.");
    private static readonly PropertyInfo HostPlatformProperty =
        typeof(NetHostGameService).GetProperty(nameof(NetHostGameService.Platform), BindingFlags.Instance | BindingFlags.Public)
        ?? throw new InvalidOperationException("NetHostGameService.Platform property was not found.");
    private static readonly FieldInfo LobbySteamIdField =
        typeof(SteamClientConnectionInitializer).GetField("_lobbySteamId", BindingFlags.Instance | BindingFlags.NonPublic)
        ?? throw new InvalidOperationException("SteamClientConnectionInitializer._lobbySteamId field was not found.");

    public static bool LocalIsMobile { get; set; }
    public static bool ForceWebRtcClient { get; set; }
    public static Func<ulong, ILobbyDataAdapter> LobbyAdapterFactory { get; set; } =
        static lobbyId => new SteamworksNetLobbyDataAdapter(new SteamworksLobbyApi(), lobbyId);
    public static Func<IPeerConnectionFactory> PeerConnectionFactory { get; set; } =
        static () => new NativePeerConnectionFactory();

    public static void Apply(Harmony harmony) =>
        harmony.PatchAll(typeof(CompositeHostPatcher).Assembly);

    public static bool ShouldUseWebRtcClient(
        ILobbyDataAdapter lobby,
        bool localIsMobile,
        bool forceWebRtcClient = false)
    {
        if (forceWebRtcClient)
        {
            return true;
        }

        if (lobby.GetLobbyData(LobbyDataSchema.ModVersionKey) != LobbyDataSchema.ModVersion)
        {
            return false;
        }

        if (localIsMobile)
        {
            return true;
        }

        foreach (var member in lobby.LobbyMembers)
        {
            var caps = lobby.GetLobbyMemberData(member, LobbyDataSchema.CapsKey) ?? "";
            if (caps.Split(',')
                .Any(cap => string.Equals(
                    cap.Trim(),
                    LobbyDataSchema.MobileWebRtcCaps,
                    StringComparison.OrdinalIgnoreCase)))
            {
                return true;
            }

            var platform = lobby.GetLobbyMemberData(member, LobbyDataSchema.PlatformKey) ?? "";
            if (string.Equals(platform, LobbyDataSchema.MobilePlatform, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    private static void SetCompositeHost(NetHostGameService gameService, NetHost host)
    {
        NetHostField.SetValue(gameService, host);
        HostPlatformProperty.SetValue(gameService, PlatformType.Steam);
    }

    [HarmonyPatch(typeof(NetHostGameService), nameof(NetHostGameService.StartSteamHost))]
    private static class NetHostGameServiceStartSteamHostPatch
    {
        private static bool Prefix(
            NetHostGameService __instance,
            int maxClients,
            ref Task<NetErrorInfo?> __result)
        {
            __result = StartCompositeHostAsync(__instance, maxClients);
            return false;
        }

        private static async Task<NetErrorInfo?> StartCompositeHostAsync(
            NetHostGameService gameService,
            int maxClients)
        {
            var (host, error) = await CompositeNetHostFactory.StartAsync(
                gameService,
                maxClients,
                LobbyAdapterFactory,
                PeerConnectionFactory(),
                CancellationToken.None);
            if (host is not null)
            {
                SetCompositeHost(gameService, host);
            }

            return error;
        }
    }

    [HarmonyPatch(typeof(NInvitePlayersButton), nameof(NInvitePlayersButton.Initialize))]
    private static class NInvitePlayersButtonInitializePatch
    {
        private static void Postfix(NInvitePlayersButton __instance, StartRunLobby lobby)
        {
            MobileHostInviteCodeUi.Install(__instance, lobby);
        }
    }

    [HarmonyPatch(typeof(SteamClientConnectionInitializer), nameof(SteamClientConnectionInitializer.Connect))]
    private static class SteamClientConnectionInitializerConnectPatch
    {
        private static bool Prefix(
            SteamClientConnectionInitializer __instance,
            NetClientGameService gameService,
            CancellationToken cancelToken,
            ref Task<NetErrorInfo?> __result)
        {
            var lobbyId = (ulong?)LobbySteamIdField.GetValue(__instance);
            if (!lobbyId.HasValue)
            {
                return true;
            }

            ILobbyDataAdapter? lobby = null;
            try
            {
                lobby = LobbyAdapterFactory(lobbyId.Value);
                if (!ShouldUseWebRtcClient(lobby, LocalIsMobile, ForceWebRtcClient))
                {
                    lobby.Dispose();
                    return true;
                }

                var initializer = new WebRtcClientConnectionInitializer(
                    () => lobby,
                    PeerConnectionFactory());
                __result = initializer.Connect(gameService, cancelToken);
                return false;
            }
            catch
            {
                lobby?.Dispose();
                return true;
            }
        }
    }
}

using System;
using System.Threading.Tasks;
using Sts2Crossplay.EchoTest;
using Sts2Crossplay.EchoTest.Signaling;
using Xunit;

namespace Sts2Crossplay.Tests;

public sealed class SteamLobbySmokeTestTests
{
    [Fact]
    public async Task HostProbePublishesRequiredLobbyDataAndAcknowledgesClient()
    {
        var api = new FakeSteamworksLobbyApi(localSteamId: 111);
        var hostTask = SteamLobbySmokeTest.RunHostAsync(api, timeoutMilliseconds: 1000);

        var lobbyId = await api.WaitForCreatedLobbyAsync();
        api.SetMemberDataForTest(lobbyId, 222, LobbyDataSchema.SteamProbeClientKey, "client-ready");

        var result = await hostTask;

        Assert.Equal(0, result);
        Assert.Equal(LobbyDataSchema.ModVersion, api.GetLobbyData(lobbyId, LobbyDataSchema.ModVersionKey));
        Assert.Equal("111", api.GetLobbyData(lobbyId, LobbyDataSchema.HostIdKey));
        Assert.Equal("host-seen", api.GetLobbyMemberData(lobbyId, 111, LobbyDataSchema.SteamProbeSeenKey(222)));
    }

    [Fact]
    public async Task ClientProbePublishesProbeAndWaitsForHostAck()
    {
        var api = new FakeSteamworksLobbyApi(localSteamId: 222);
        var lobbyId = api.CreateLobbyForTest(999, [111]);
        api.SetLobbyData(lobbyId, LobbyDataSchema.ModVersionKey, LobbyDataSchema.ModVersion);
        api.SetLobbyData(lobbyId, LobbyDataSchema.CapsKey, "steam,webrtc");
        api.SetLobbyData(lobbyId, LobbyDataSchema.HostIdKey, "111");
        api.SetLobbyData(lobbyId, LobbyDataSchema.SignalingProtocolKey, LobbyDataSchema.SignalingProtocol);

        var clientTask = SteamLobbySmokeTest.RunClientAsync(api, lobbyId, timeoutMilliseconds: 1000);
        api.SetMemberDataForTest(lobbyId, 111, LobbyDataSchema.SteamProbeSeenKey(222), "host-seen");

        var result = await clientTask;

        Assert.Equal(0, result);
        Assert.Equal("client-ready", api.GetLobbyMemberData(lobbyId, 222, LobbyDataSchema.SteamProbeClientKey));
    }

    [Fact]
    public void FormatSmokeExceptionExplainsMissingSteamworksNativeLibrary()
    {
        var message = SteamLobbySmokeTest.FormatSmokeException(new DllNotFoundException("Unable to load shared library 'steam_api'"));

        Assert.Contains("Steamworks native library could not be loaded", message);
        Assert.Contains("STEAMWORKS_SDK_REDIST", message);
    }
}

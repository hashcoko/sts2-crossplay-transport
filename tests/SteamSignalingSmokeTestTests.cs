using System.Threading.Tasks;
using Sts2Crossplay.EchoTest;
using Sts2Crossplay.EchoTest.Signaling;
using Sts2Crossplay.EchoTest.Steam;
using Xunit;

namespace Sts2Crossplay.Tests;

public sealed class SteamSignalingSmokeTestTests
{
    [Fact]
    public async Task HostAndClientOpenDataChannelThroughSteamLobbyAdapter()
    {
        var hostApi = new FakeSteamworksLobbyApi(localSteamId: 111);
        var lobbyId = hostApi.CreateLobbyForTest(999, [111, 222]);
        var clientApi = hostApi.ForLocalSteamId(222);
        var factory = new FakePeerConnectionFactory();

        var hostTask = SteamSignalingSmokeTest.RunHostAsync(
            hostApi,
            factory,
            existingLobbyId: lobbyId,
            timeoutMilliseconds: 1000);
        var clientTask = SteamSignalingSmokeTest.RunClientAsync(
            clientApi,
            factory,
            lobbyId,
            timeoutMilliseconds: 1000);

        var results = await Task.WhenAll(hostTask, clientTask);

        Assert.Equal(new[] { 0, 0 }, results);
        Assert.DoesNotContain(111UL, hostApi.GetLobbyMembers(lobbyId));
        Assert.DoesNotContain(222UL, hostApi.GetLobbyMembers(lobbyId));
    }

    [Fact]
    public async Task ClientRejectsSameSteamAccountAsHostBeforeOpeningDataChannel()
    {
        var api = new FakeSteamworksLobbyApi(localSteamId: 111);
        var lobbyId = api.CreateLobbyForTest(999, [111]);
        api.SetLobbyData(lobbyId, LobbyDataSchema.ModVersionKey, LobbyDataSchema.ModVersion);
        api.SetLobbyData(lobbyId, LobbyDataSchema.CapsKey, "steam,webrtc");
        api.SetLobbyData(lobbyId, LobbyDataSchema.HostIdKey, "111");
        api.SetLobbyData(lobbyId, LobbyDataSchema.SignalingProtocolKey, LobbyDataSchema.SignalingProtocol);

        var result = await SteamSignalingSmokeTest.RunClientAsync(
            api,
            new FakePeerConnectionFactory(),
            lobbyId,
            timeoutMilliseconds: 1000);

        Assert.Equal(1, result);
        Assert.Contains(lobbyId, api.LeaveLobbyCalls);
        Assert.DoesNotContain(111UL, api.GetLobbyMembers(lobbyId));
    }

    [Fact]
    public async Task HostReportsCreateLobbyFailureBeforeStartingSignaling()
    {
        var api = new FakeSteamworksLobbyApi(localSteamId: 111)
        {
            NextCreateLobbyResult = new SteamLobbyCreateResult(
                Success: false,
                LobbyId: 0,
                Result: "AccessDenied"),
        };

        var result = await SteamSignalingSmokeTest.RunHostAsync(
            api,
            new FakePeerConnectionFactory(),
            existingLobbyId: null,
            timeoutMilliseconds: 1000);

        Assert.Equal(1, result);
    }

    [Fact]
    public async Task ClientStopsCallbackPumpWhenJoinLobbyFails()
    {
        var api = new FakeSteamworksLobbyApi(localSteamId: 222)
        {
            NextJoinLobbyResult = new SteamLobbyJoinResult(
                Success: false,
                LobbyId: 999,
                Result: "AccessDenied"),
        };

        var result = await SteamSignalingSmokeTest.RunClientAsync(
            api,
            new FakePeerConnectionFactory(),
            999,
            timeoutMilliseconds: 1000);

        Assert.Equal(1, result);
        await AssertCallbackPumpStoppedAsync(api);
    }

    [Fact]
    public async Task ClientStopsCallbackPumpWhenSameSteamAccountRejected()
    {
        var api = new FakeSteamworksLobbyApi(localSteamId: 111);
        var lobbyId = api.CreateLobbyForTest(999, [111]);
        api.SetLobbyData(lobbyId, LobbyDataSchema.ModVersionKey, LobbyDataSchema.ModVersion);
        api.SetLobbyData(lobbyId, LobbyDataSchema.CapsKey, "steam,webrtc");
        api.SetLobbyData(lobbyId, LobbyDataSchema.HostIdKey, "111");
        api.SetLobbyData(lobbyId, LobbyDataSchema.SignalingProtocolKey, LobbyDataSchema.SignalingProtocol);

        var result = await SteamSignalingSmokeTest.RunClientAsync(
            api,
            new FakePeerConnectionFactory(),
            lobbyId,
            timeoutMilliseconds: 1000);

        Assert.Equal(1, result);
        await AssertCallbackPumpStoppedAsync(api);
        Assert.Contains(lobbyId, api.LeaveLobbyCalls);
        Assert.DoesNotContain(111UL, api.GetLobbyMembers(lobbyId));
    }

    private static async Task AssertCallbackPumpStoppedAsync(FakeSteamworksLobbyApi api)
    {
        var callbacksAfterReturn = api.RunCallbacksCount;
        Assert.True(callbacksAfterReturn > 0);

        await Task.Delay(80);

        Assert.Equal(callbacksAfterReturn, api.RunCallbacksCount);
    }
}

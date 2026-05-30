using System;
using System.IO;
using System.Threading.Tasks;
using Sts2Crossplay.EchoTest;
using Sts2Crossplay.EchoTest.Signaling;
using Sts2Crossplay.EchoTest.Steam;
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
        Assert.Contains(
            api.MemberDataWrites,
            write => write.LobbyId == lobbyId &&
                     write.MemberId == 111 &&
                     write.Key == LobbyDataSchema.SteamProbeSeenKey(222) &&
                     write.Value == "host-seen");
        Assert.DoesNotContain(111UL, api.GetLobbyMembers(lobbyId));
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
        Assert.Contains(
            api.MemberDataWrites,
            write => write.LobbyId == lobbyId &&
                     write.MemberId == 222 &&
                     write.Key == LobbyDataSchema.SteamProbeClientKey &&
                     write.Value == "client-ready");
        Assert.DoesNotContain(222UL, api.GetLobbyMembers(lobbyId));
    }

    [Fact]
    public async Task ClientProbeRejectsSameSteamAccountAsHost()
    {
        var api = new FakeSteamworksLobbyApi(localSteamId: 111);
        var lobbyId = api.CreateLobbyForTest(999, [111]);
        api.SetLobbyData(lobbyId, LobbyDataSchema.ModVersionKey, LobbyDataSchema.ModVersion);
        api.SetLobbyData(lobbyId, LobbyDataSchema.CapsKey, "steam,webrtc");
        api.SetLobbyData(lobbyId, LobbyDataSchema.HostIdKey, "111");
        api.SetLobbyData(lobbyId, LobbyDataSchema.SignalingProtocolKey, LobbyDataSchema.SignalingProtocol);

        var result = await SteamLobbySmokeTest.RunClientAsync(api, lobbyId, timeoutMilliseconds: 1000);

        Assert.Equal(1, result);
        Assert.Null(api.GetLobbyMemberData(lobbyId, 111, LobbyDataSchema.SteamProbeClientKey));
        Assert.Contains(lobbyId, api.LeaveLobbyCalls);
        Assert.DoesNotContain(111UL, api.GetLobbyMembers(lobbyId));
    }

    [Fact]
    public async Task HostProbeLeavesLobbyAndStopsCallbackPumpWhenWaitingForClientTimesOut()
    {
        var api = new FakeSteamworksLobbyApi(localSteamId: 111);
        var hostTask = SteamLobbySmokeTest.RunHostAsync(api, timeoutMilliseconds: 40);

        var lobbyId = await api.WaitForCreatedLobbyAsync();
        await Assert.ThrowsAsync<SteamLobbySmokeTimeoutException>(() => hostTask);

        Assert.DoesNotContain(111UL, api.GetLobbyMembers(lobbyId));
        await AssertCallbackPumpStoppedAsync(api);
    }

    [Fact]
    public async Task HostProbeStopsCallbackPumpWhenCreateLobbyFails()
    {
        var api = new FakeSteamworksLobbyApi(localSteamId: 111)
        {
            NextCreateLobbyResult = new SteamLobbyCreateResult(
                Success: false,
                LobbyId: 0,
                Result: "AccessDenied"),
        };

        var result = await SteamLobbySmokeTest.RunHostAsync(api, timeoutMilliseconds: 1000);

        Assert.Equal(1, result);
        await AssertCallbackPumpStoppedAsync(api);
    }

    [Fact]
    public async Task ClientProbeStopsCallbackPumpWhenJoinLobbyFails()
    {
        var api = new FakeSteamworksLobbyApi(localSteamId: 222)
        {
            NextJoinLobbyResult = new SteamLobbyJoinResult(
                Success: false,
                LobbyId: 999,
                Result: "AccessDenied"),
        };

        var result = await SteamLobbySmokeTest.RunClientAsync(api, 999, timeoutMilliseconds: 1000);

        Assert.Equal(1, result);
        await AssertCallbackPumpStoppedAsync(api);
    }

    [Fact]
    public async Task ClientProbeStopsCallbackPumpWhenSameSteamAccountRejected()
    {
        var api = new FakeSteamworksLobbyApi(localSteamId: 111);
        var lobbyId = api.CreateLobbyForTest(999, [111]);
        api.SetLobbyData(lobbyId, LobbyDataSchema.ModVersionKey, LobbyDataSchema.ModVersion);
        api.SetLobbyData(lobbyId, LobbyDataSchema.CapsKey, "steam,webrtc");
        api.SetLobbyData(lobbyId, LobbyDataSchema.HostIdKey, "111");
        api.SetLobbyData(lobbyId, LobbyDataSchema.SignalingProtocolKey, LobbyDataSchema.SignalingProtocol);

        var result = await SteamLobbySmokeTest.RunClientAsync(api, lobbyId, timeoutMilliseconds: 1000);

        Assert.Equal(1, result);
        await AssertCallbackPumpStoppedAsync(api);
    }

    [Fact]
    public void FormatSmokeExceptionExplainsMissingSteamworksNativeLibrary()
    {
        var message = SteamLobbySmokeTest.FormatSmokeException(new DllNotFoundException("Unable to load shared library 'steam_api'"));

        Assert.Contains("Steamworks native library could not be loaded", message);
        Assert.Contains("STEAMWORKS_SDK_REDIST", message);
    }

    [Fact]
    public void FormatSmokeExceptionMentionsBundledSts2RuntimeOnAppleSilicon()
    {
        var message = SteamLobbySmokeTest.FormatSmokeException(
            new FileNotFoundException("Could not load Steamworks.NET", "Steamworks.NET.dll"));

        Assert.Contains("UseSts2Steamworks=true", message);
        Assert.Contains("Sts2DataDir", message);
    }

    [Fact]
    public void SmokeCommandsParseExplicitTimeout()
    {
        Assert.Equal(300000, SteamLobbySmokeTest.ReadTimeoutMilliseconds(
            ["--appid", "480"],
            defaultTimeoutMilliseconds: 300000));
        Assert.Equal(120000, SteamLobbySmokeTest.ReadTimeoutMilliseconds(
            ["--appid", "480", "--timeout-ms", "120000"],
            defaultTimeoutMilliseconds: 300000));
    }

    [Theory]
    [InlineData("--timeout-ms")]
    [InlineData("--timeout-ms,0")]
    [InlineData("--timeout-ms,-1")]
    [InlineData("--timeout-ms,nope")]
    public void SmokeCommandsRejectInvalidTimeout(string csvArgs)
    {
        var args = csvArgs.Split(',', StringSplitOptions.RemoveEmptyEntries);

        Assert.Throws<ArgumentException>(() =>
            SteamLobbySmokeTest.ReadTimeoutMilliseconds(
                args,
                defaultTimeoutMilliseconds: 300000));
    }

    [Fact]
    public void FormatSmokeExceptionExplainsSmokeTimeout()
    {
        var message = SteamLobbySmokeTest.FormatSmokeException(
            new SteamLobbySmokeTimeoutException(
                "waiting for a remote client probe",
                timeoutMilliseconds: 45000,
                lobbyId: 123,
                localSteamId: 111,
                hint: "Start the client with a second Steam account."));

        Assert.Contains("Steam lobby smoke timed out", message);
        Assert.Contains("waiting for a remote client probe", message);
        Assert.Contains("lobby=123", message);
        Assert.Contains("second Steam account", message);
    }

    [Fact]
    public void FormatSmokeExceptionRedactsLocalSteamIdFromSmokeTimeout()
    {
        var message = SteamLobbySmokeTest.FormatSmokeException(
            new SteamLobbySmokeTimeoutException(
                "waiting for a remote client probe",
                timeoutMilliseconds: 45000,
                lobbyId: 123,
                localSteamId: 4242424242424242,
                hint: "Start the client with a second Steam account."));

        Assert.DoesNotContain("4242424242424242", message);
        Assert.Contains("localSteamId=<redacted>", message);
    }

    [Fact]
    public void FormatSmokeExceptionDoesNotExposeRawTaskCanceledMessage()
    {
        var message = SteamLobbySmokeTest.FormatSmokeException(new OperationCanceledException());

        Assert.DoesNotContain("A task was canceled", message);
        Assert.Contains("Steam lobby smoke timed out", message);
    }

    [Fact]
    public void FormatSmokeExceptionSanitizesUnexpectedExceptionMessages()
    {
        var message = SteamLobbySmokeTest.FormatSmokeException(
            new InvalidOperationException(
                "Probe failed at /Users/example/private/sts2 with localSteamId=4242424242424242"));

        Assert.DoesNotContain("/Users/example/private", message);
        Assert.DoesNotContain("4242424242424242", message);
        Assert.Contains("<local path>", message);
        Assert.Contains("localSteamId=<redacted>", message);
    }

    private static async Task AssertCallbackPumpStoppedAsync(FakeSteamworksLobbyApi api)
    {
        var callbacksAfterReturn = api.RunCallbacksCount;
        Assert.True(callbacksAfterReturn > 0);

        await Task.Delay(80);

        Assert.Equal(callbacksAfterReturn, api.RunCallbacksCount);
    }
}

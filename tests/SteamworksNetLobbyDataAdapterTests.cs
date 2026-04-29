using System;
using System.Linq;
using Sts2Crossplay.EchoTest.Signaling;
using Xunit;

namespace Sts2Crossplay.Tests;

public sealed class SteamworksNetLobbyDataAdapterTests
{
    [Fact]
    public void ReadsAndWritesLobbyAndMemberData()
    {
        var api = new FakeSteamworksLobbyApi(localSteamId: 111);
        var lobbyId = api.CreateLobbyForTest(999, [111, 222]);
        using var adapter = new SteamworksNetLobbyDataAdapter(api, lobbyId);

        adapter.SetLobbyData(LobbyDataSchema.ModVersionKey, LobbyDataSchema.ModVersion);
        adapter.SetLobbyMemberData(LobbyDataSchema.CapsKey, "steam,webrtc");

        Assert.Equal(LobbyDataSchema.ModVersion, adapter.GetLobbyData(LobbyDataSchema.ModVersionKey));
        Assert.Equal("steam,webrtc", adapter.GetLobbyMemberData(111, LobbyDataSchema.CapsKey));
        Assert.Equal(new ulong[] { 111, 222 }, adapter.LobbyMembers.OrderBy(id => id));
    }

    [Fact]
    public void PublishesLobbyRoomUpdatesByScanningKnownLobbyKeys()
    {
        var api = new FakeSteamworksLobbyApi(localSteamId: 111);
        var lobbyId = api.CreateLobbyForTest(999, [111, 222]);
        using var adapter = new SteamworksNetLobbyDataAdapter(api, lobbyId);
        string? seen = null;
        adapter.LobbyDataUpdated += (member, key, value) => seen = $"{member}:{key}:{value}";

        api.SetLobbyData(lobbyId, LobbyDataSchema.ModVersionKey, LobbyDataSchema.ModVersion);

        Assert.Equal($"999:{LobbyDataSchema.ModVersionKey}:{LobbyDataSchema.ModVersion}", seen);
    }

    [Fact]
    public void PublishesMemberUpdatesByScanningKnownLocalKeys()
    {
        var api = new FakeSteamworksLobbyApi(localSteamId: 111);
        var lobbyId = api.CreateLobbyForTest(999, [111, 222]);
        using var adapter = new SteamworksNetLobbyDataAdapter(api, lobbyId);
        string? seen = null;
        adapter.LobbyDataUpdated += (member, key, value) => seen = $"{member}:{key}:{value}";

        api.SetMemberDataForTest(lobbyId, 222, LobbyDataSchema.OfferKey(111), "encoded-offer");

        Assert.Equal($"222:{LobbyDataSchema.OfferKey(111)}:encoded-offer", seen);
    }

    [Fact]
    public void PublishesMemberJoinAndLeaveEvents()
    {
        var api = new FakeSteamworksLobbyApi(localSteamId: 111);
        var lobbyId = api.CreateLobbyForTest(999, [111]);
        using var adapter = new SteamworksNetLobbyDataAdapter(api, lobbyId);
        ulong joined = 0;
        ulong left = 0;
        adapter.MemberJoined += id => joined = id;
        adapter.MemberLeft += id => left = id;

        api.SetMemberDataForTest(lobbyId, 222, LobbyDataSchema.CapsKey, "webrtc");
        api.LeaveMemberForTest(lobbyId, 222);

        Assert.Equal((ulong)222, joined);
        Assert.Equal((ulong)222, left);
    }

    [Fact]
    public void RejectsOversizedLobbyValuesBeforeCallingSteam()
    {
        var api = new FakeSteamworksLobbyApi(localSteamId: 111);
        var lobbyId = api.CreateLobbyForTest(999, [111]);
        using var adapter = new SteamworksNetLobbyDataAdapter(api, lobbyId);

        Assert.Throws<ArgumentException>(() =>
            adapter.SetLobbyData("valid_key", new string('x', LobbyDataSchema.MaxSteamLobbyValueBytes + 1)));
    }

    [Fact]
    public void ThrowsWhenLobbyDataWriteFails()
    {
        var api = new FakeSteamworksLobbyApi(localSteamId: 111) { FailSetLobbyData = true };
        var lobbyId = api.CreateLobbyForTest(999, [111]);
        using var adapter = new SteamworksNetLobbyDataAdapter(api, lobbyId);

        var ex = Assert.Throws<SteamLobbyDataWriteException>(() =>
            adapter.SetLobbyData(LobbyDataSchema.ModVersionKey, LobbyDataSchema.ModVersion));

        Assert.Contains("mod_version", ex.Message);
        Assert.Equal(lobbyId, ex.LobbyId);
    }
}

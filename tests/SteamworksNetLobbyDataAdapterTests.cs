using System.Linq;
using Sts2Crossplay.EchoTest.Signaling;
using Sts2Crossplay.EchoTest.Steam;
using Xunit;

namespace Sts2Crossplay.Tests;

public sealed class SteamworksNetLobbyDataAdapterTests
{
    [Fact]
    public void FakeSteamworksApiStoresLobbyAndMemberData()
    {
        var api = new FakeSteamworksLobbyApi(localSteamId: 111);
        var created = api.CreateLobbyForTest(999, [111, 222]);

        api.SetLobbyData(created, LobbyDataSchema.ModVersionKey, LobbyDataSchema.ModVersion);
        api.SetLobbyMemberData(created, LobbyDataSchema.CapsKey, "steam,webrtc");

        Assert.Equal(LobbyDataSchema.ModVersion, api.GetLobbyData(created, LobbyDataSchema.ModVersionKey));
        Assert.Equal("steam,webrtc", api.GetLobbyMemberData(created, 111, LobbyDataSchema.CapsKey));
        Assert.Equal(new ulong[] { 111, 222 }, api.GetLobbyMembers(created).OrderBy(id => id));
    }
}

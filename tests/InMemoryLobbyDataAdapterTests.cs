using System.Linq;
using Sts2Crossplay.EchoTest.Signaling;
using Xunit;

namespace Sts2Crossplay.Tests;

public sealed class InMemoryLobbyDataAdapterTests
{
    [Fact]
    public void PublishesLobbyAndMemberDataUpdates()
    {
        var state = new InMemoryLobbyState(777);
        var alice = new InMemoryLobbyDataAdapter(state, 111);
        var bob = new InMemoryLobbyDataAdapter(state, 222);
        string? seen = null;
        bob.LobbyDataUpdated += (member, key, value) => seen = $"{member}:{key}:{value}";

        alice.SetLobbyMemberData("caps", "webrtc");

        Assert.Equal("111:caps:webrtc", seen);
        Assert.Equal("webrtc", bob.GetLobbyMemberData(111, "caps"));
        Assert.Contains((ulong)111, bob.LobbyMembers);
        Assert.Contains((ulong)222, alice.LobbyMembers);
    }

    [Fact]
    public void ReportsMembersInStableOrder()
    {
        var state = new InMemoryLobbyState(777);
        _ = new InMemoryLobbyDataAdapter(state, 333);
        _ = new InMemoryLobbyDataAdapter(state, 111);
        _ = new InMemoryLobbyDataAdapter(state, 222);

        Assert.Equal(new ulong[] { 111, 222, 333 }, state.Members.ToArray());
    }
}

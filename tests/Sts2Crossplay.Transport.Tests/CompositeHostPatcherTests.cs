using Sts2Crossplay.EchoTest.Signaling;
using Sts2Crossplay.Transport.Patches;
using Xunit;

namespace Sts2Crossplay.Transport.Tests;

public sealed class CompositeHostPatcherTests
{
    [Fact]
    public void ShouldUseWebRtcClient_returns_false_when_mod_version_absent()
    {
        using var lobby = new InMemoryLobbyDataAdapter(new InMemoryLobbyState(777), 111);

        Assert.False(CompositeHostPatcher.ShouldUseWebRtcClient(lobby, localIsMobile: false));
    }

    [Fact]
    public void ShouldUseWebRtcClient_returns_false_for_pc_without_mobile_peer_marker()
    {
        var state = new InMemoryLobbyState(777);
        using var hostLobby = new InMemoryLobbyDataAdapter(state, 111);
        using var peerLobby = new InMemoryLobbyDataAdapter(state, 222);
        hostLobby.SetLobbyData(LobbyDataSchema.ModVersionKey, LobbyDataSchema.ModVersion);
        peerLobby.SetLobbyMemberData(LobbyDataSchema.CapsKey, "steam,webrtc");

        Assert.False(CompositeHostPatcher.ShouldUseWebRtcClient(hostLobby, localIsMobile: false));
    }

    [Fact]
    public void ShouldUseWebRtcClient_returns_true_for_mobile_local_side()
    {
        using var lobby = new InMemoryLobbyDataAdapter(new InMemoryLobbyState(777), 111);
        lobby.SetLobbyData(LobbyDataSchema.ModVersionKey, LobbyDataSchema.ModVersion);

        Assert.True(CompositeHostPatcher.ShouldUseWebRtcClient(lobby, localIsMobile: true));
    }

    [Fact]
    public void ShouldUseWebRtcClient_returns_true_when_peer_caps_mark_mobile_webrtc()
    {
        var state = new InMemoryLobbyState(777);
        using var hostLobby = new InMemoryLobbyDataAdapter(state, 111);
        using var peerLobby = new InMemoryLobbyDataAdapter(state, 222);
        hostLobby.SetLobbyData(LobbyDataSchema.ModVersionKey, LobbyDataSchema.ModVersion);
        peerLobby.SetLobbyMemberData(LobbyDataSchema.CapsKey, "webrtc-mobile");

        Assert.True(CompositeHostPatcher.ShouldUseWebRtcClient(hostLobby, localIsMobile: false));
    }

    [Fact]
    public void ShouldUseWebRtcClient_returns_true_when_peer_platform_is_mobile()
    {
        var state = new InMemoryLobbyState(777);
        using var hostLobby = new InMemoryLobbyDataAdapter(state, 111);
        using var peerLobby = new InMemoryLobbyDataAdapter(state, 222);
        hostLobby.SetLobbyData(LobbyDataSchema.ModVersionKey, LobbyDataSchema.ModVersion);
        peerLobby.SetLobbyMemberData("platform", "mobile");

        Assert.True(CompositeHostPatcher.ShouldUseWebRtcClient(hostLobby, localIsMobile: false));
    }

    [Fact]
    public void ShouldUseWebRtcClient_returns_true_when_forced()
    {
        using var lobby = new InMemoryLobbyDataAdapter(new InMemoryLobbyState(777), 111);

        Assert.True(CompositeHostPatcher.ShouldUseWebRtcClient(
            lobby,
            localIsMobile: false,
            forceWebRtcClient: true));
    }
}

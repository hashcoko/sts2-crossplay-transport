using System.Threading;
using System.Threading.Tasks;
using Sts2Crossplay.EchoTest.Signaling;
using Xunit;

namespace Sts2Crossplay.Tests;

public sealed class LobbySignalingChannelTests
{
    [Fact]
    public async Task HostAndClientExchangeOfferAnswerAndCandidates()
    {
        var lobby = new InMemoryLobbyState(999);
        using var hostLobby = new InMemoryLobbyDataAdapter(lobby, 111);
        using var clientLobby = new InMemoryLobbyDataAdapter(lobby, 222);
        var factory = new FakePeerConnectionFactory();

        var host = new LobbySignalingChannel(hostLobby, factory, 222);
        var client = new LobbySignalingChannel(clientLobby, factory, 111);

        var hostTask = host.ConnectAsHostAsync(CancellationToken.None);
        var clientTask = client.ConnectAsClientAsync(CancellationToken.None);

        await Task.WhenAll(hostTask, clientTask);

        Assert.Equal("offer-sdp-111-to-222", factory.Client.RemoteSetOnClient);
        Assert.Equal("answer-sdp-222-to-111", factory.Host.RemoteSetOnHost);
        Assert.Contains(("candidate-host", "0"), factory.Client.RemoteCandidates);
        Assert.Contains(("candidate-client", "0"), factory.Host.RemoteCandidates);
    }
}

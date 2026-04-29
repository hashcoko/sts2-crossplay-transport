using System.Threading.Tasks;
using Sts2Crossplay.EchoTest;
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
    }
}

using System;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Sts2Crossplay.EchoTest.Signaling;

namespace Sts2Crossplay.EchoTest;

internal static class SignalingEchoTest
{
    public static int Run()
    {
        return RunAsync().GetAwaiter().GetResult();
    }

    private static async Task<int> RunAsync()
    {
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        var lobbyState = new InMemoryLobbyState(999);
        using var hostLobby = new InMemoryLobbyDataAdapter(lobbyState, 111);
        using var clientLobby = new InMemoryLobbyDataAdapter(lobbyState, 222);
        var factory = new NativePeerConnectionFactory();

        using var hostSignaling = new LobbySignalingChannel(hostLobby, factory, 222);
        using var clientSignaling = new LobbySignalingChannel(clientLobby, factory, 111);

        var hostChannelTask = hostSignaling.ConnectAsHostAsync(cts.Token);
        var clientChannelTask = clientSignaling.ConnectAsClientAsync(cts.Token);
        var channels = await Task.WhenAll(hostChannelTask, clientChannelTask);
        using var hostChannel = channels[0];
        using var clientChannel = channels[1];

        var pongs = 0;
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        clientChannel.MessageReceived += bytes =>
        {
            var text = Encoding.UTF8.GetString(bytes);
            if (!text.StartsWith("ping-", StringComparison.Ordinal)) return;
            clientChannel.Send(Encoding.UTF8.GetBytes(text.Replace("ping-", "pong-")));
        };
        hostChannel.MessageReceived += bytes =>
        {
            var text = Encoding.UTF8.GetString(bytes);
            if (!text.StartsWith("pong-", StringComparison.Ordinal)) return;
            if (Interlocked.Increment(ref pongs) >= 10) done.TrySetResult();
        };

        for (var i = 1; i <= 10; i++)
        {
            hostChannel.Send(Encoding.UTF8.GetBytes($"ping-{i}"));
        }

        await done.Task.WaitAsync(cts.Token);
        Console.Error.WriteLine(
            "SUCCESS - signaling-inproc opened data channel and exchanged 10 ping/pong messages");
        return 0;
    }
}

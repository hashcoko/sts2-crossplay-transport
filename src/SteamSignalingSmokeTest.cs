using System;
using System.Globalization;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Sts2Crossplay.EchoTest.Signaling;
using Sts2Crossplay.EchoTest.Steam;

namespace Sts2Crossplay.EchoTest;

public static class SteamSignalingSmokeTest
{
    private const int DefaultTimeoutMilliseconds = 300000;

    public static int RunHost(string[] args) =>
        RunWithRealSteam(args, steam =>
            RunHostAsync(
                steam,
                new NativePeerConnectionFactory(),
                existingLobbyId: null,
                timeoutMilliseconds: SteamLobbySmokeTest.ReadTimeoutMilliseconds(
                    args,
                    DefaultTimeoutMilliseconds)));

    public static int RunClient(string[] args) =>
        RunWithRealSteam(args, steam =>
        {
            if (args.Length == 0 ||
                !ulong.TryParse(args[0], NumberStyles.None, CultureInfo.InvariantCulture, out var lobbyId))
            {
                Console.Error.WriteLine("usage: steam-signaling-client <lobbyId> [--appid <id>] [--timeout-ms <ms>]");
                return Task.FromResult(2);
            }
            return RunClientAsync(
                steam,
                new NativePeerConnectionFactory(),
                lobbyId,
                timeoutMilliseconds: SteamLobbySmokeTest.ReadTimeoutMilliseconds(
                    args,
                    DefaultTimeoutMilliseconds));
        });

    public static async Task<int> RunHostAsync(
        ISteamworksLobbyApi steam,
        IPeerConnectionFactory peerFactory,
        ulong? existingLobbyId,
        int timeoutMilliseconds)
    {
        using var timeout = new CancellationTokenSource(timeoutMilliseconds);
        var pump = SteamLobbySmokeTest.PumpCallbacksAsync(steam, timeout.Token);
        var lobbyId = existingLobbyId;
        ulong? lobbyToLeave = lobbyId;
        try
        {
            if (!lobbyId.HasValue)
            {
                var created = await steam.CreateLobbyAsync(
                    SteamLobbyVisibility.FriendsOnly,
                    4,
                    timeout.Token);
                if (!created.Success)
                {
                    Console.Error.WriteLine($"CreateLobby failed: {created.Result}");
                    return 1;
                }

                lobbyId = created.LobbyId;
                lobbyToLeave = lobbyId;
            }

            using var adapter = new SteamworksNetLobbyDataAdapter(steam, lobbyId.Value);
            adapter.SetLobbyData(LobbyDataSchema.ModVersionKey, LobbyDataSchema.ModVersion);
            adapter.SetLobbyData(LobbyDataSchema.CapsKey, "steam,webrtc");
            adapter.SetLobbyData(LobbyDataSchema.HostIdKey, steam.LocalSteamId.ToString(CultureInfo.InvariantCulture));
            adapter.SetLobbyData(LobbyDataSchema.SignalingProtocolKey, LobbyDataSchema.SignalingProtocol);
            adapter.SetLobbyMemberData(LobbyDataSchema.CapsKey, "steam,webrtc");
            Console.Out.WriteLine($"LOBBY {lobbyId.Value}");

            var remoteSteamId = await SteamLobbySmokeTest.WaitForClientProbeAsync(
                adapter,
                timeout.Token,
                timeoutMilliseconds);
            using var channel = new LobbySignalingChannel(adapter, peerFactory, remoteSteamId);
            using var data = await channel.ConnectAsHostAsync(timeout.Token);

            var received = 0;
            var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            data.MessageReceived += bytes =>
            {
                var text = Encoding.UTF8.GetString(bytes);
                if (text.StartsWith("pong-", StringComparison.Ordinal) &&
                    Interlocked.Increment(ref received) >= 10)
                {
                    done.TrySetResult();
                }
            };

            for (var i = 1; i <= 10; i++)
            {
                data.Send(Encoding.UTF8.GetBytes($"ping-{i}"));
            }

            await SteamLobbySmokeTest.WaitForCompletionAsync(
                done.Task,
                "waiting for WebRTC ping/pong completion",
                adapter,
                timeoutMilliseconds,
                timeout.Token);
            Console.Out.WriteLine("STEAM SIGNALING OK");
            return 0;
        }
        finally
        {
            await SteamLobbySmokeTest.LeaveLobbyAndStopPumpAsync(
                steam,
                lobbyToLeave,
                timeout,
                pump);
        }
    }

    public static async Task<int> RunClientAsync(
        ISteamworksLobbyApi steam,
        IPeerConnectionFactory peerFactory,
        ulong lobbyId,
        int timeoutMilliseconds)
    {
        using var timeout = new CancellationTokenSource(timeoutMilliseconds);
        var pump = SteamLobbySmokeTest.PumpCallbacksAsync(steam, timeout.Token);
        ulong? lobbyToLeave = null;
        try
        {
            var joined = await steam.JoinLobbyAsync(lobbyId, timeout.Token);
            if (!joined.Success)
            {
                Console.Error.WriteLine($"JoinLobby failed: {joined.Result}; lobby={lobbyId}");
                return 1;
            }

            lobbyToLeave = lobbyId;
            using var adapter = new SteamworksNetLobbyDataAdapter(steam, lobbyId);
            var hostId = ulong.Parse(
                SteamLobbySmokeTest.RequireLobbyKey(adapter, LobbyDataSchema.HostIdKey),
                CultureInfo.InvariantCulture);
            if (SteamLobbySmokeTest.RejectSameSteamAccountClient(steam, hostId))
            {
                return 1;
            }
            adapter.SetLobbyMemberData(LobbyDataSchema.CapsKey, "steam,webrtc");
            adapter.SetLobbyMemberData(LobbyDataSchema.SteamProbeClientKey, "client-ready");

            using var channel = new LobbySignalingChannel(adapter, peerFactory, hostId);
            using var data = await channel.ConnectAsClientAsync(timeout.Token);

            var sent = 0;
            var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            data.MessageReceived += bytes =>
            {
                var text = Encoding.UTF8.GetString(bytes);
                if (!text.StartsWith("ping-", StringComparison.Ordinal)) return;
                data.Send(Encoding.UTF8.GetBytes(text.Replace("ping-", "pong-", StringComparison.Ordinal)));
                if (Interlocked.Increment(ref sent) >= 10) done.TrySetResult();
            };

            await SteamLobbySmokeTest.WaitForCompletionAsync(
                done.Task,
                "waiting for WebRTC ping/pong completion",
                adapter,
                timeoutMilliseconds,
                timeout.Token);
            Console.Out.WriteLine("STEAM SIGNALING OK");
            return 0;
        }
        finally
        {
            await SteamLobbySmokeTest.LeaveLobbyAndStopPumpAsync(
                steam,
                lobbyToLeave,
                timeout,
                pump);
        }
    }

    private static int RunWithRealSteam(string[] args, Func<ISteamworksLobbyApi, Task<int>> run)
    {
        try
        {
            using var appId = SteamAppIdFile.FromArgs(args);
            using var steam = new SteamworksLobbyApi();
            return run(steam).GetAwaiter().GetResult();
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine(SteamLobbySmokeTest.FormatSmokeException(ex));
            return 1;
        }
    }

}

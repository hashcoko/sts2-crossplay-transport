using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Sts2Crossplay.EchoTest.Signaling;
using Sts2Crossplay.EchoTest.Steam;

namespace Sts2Crossplay.EchoTest;

public static class SteamLobbySmokeTest
{
    internal const int DefaultTimeoutMilliseconds = 300000;

    public static int RunHost(string[] args) =>
        RunWithRealSteam(args, steam => RunHostAsync(
            steam,
            ReadTimeoutMilliseconds(args, DefaultTimeoutMilliseconds)));

    public static int RunClient(string[] args) =>
        RunWithRealSteam(args, steam =>
        {
            if (args.Length == 0 ||
                !ulong.TryParse(args[0], NumberStyles.None, CultureInfo.InvariantCulture, out var lobbyId))
            {
                Console.Error.WriteLine("usage: steam-lobby-client <lobbyId> [--appid <id>] [--timeout-ms <ms>]");
                return Task.FromResult(2);
            }
            return RunClientAsync(
                steam,
                lobbyId,
                ReadTimeoutMilliseconds(args, DefaultTimeoutMilliseconds));
        });

    public static async Task<int> RunHostAsync(ISteamworksLobbyApi steam, int timeoutMilliseconds)
    {
        using var timeout = new CancellationTokenSource(timeoutMilliseconds);
        var pump = PumpCallbacksAsync(steam, timeout.Token);
        ulong? lobbyToLeave = null;
        try
        {
            var created = await steam.CreateLobbyAsync(SteamLobbyVisibility.FriendsOnly, 4, timeout.Token);
            if (!created.Success)
            {
                Console.Error.WriteLine($"CreateLobby failed: {created.Result}");
                return 1;
            }

            var lobbyId = created.LobbyId;
            lobbyToLeave = lobbyId;
            using var adapter = new SteamworksNetLobbyDataAdapter(steam, lobbyId);
            adapter.SetLobbyData(LobbyDataSchema.ModVersionKey, LobbyDataSchema.ModVersion);
            adapter.SetLobbyData(LobbyDataSchema.CapsKey, "steam,webrtc");
            adapter.SetLobbyData(LobbyDataSchema.HostIdKey, steam.LocalSteamId.ToString(CultureInfo.InvariantCulture));
            adapter.SetLobbyData(LobbyDataSchema.SignalingProtocolKey, LobbyDataSchema.SignalingProtocol);
            adapter.SetLobbyMemberData(LobbyDataSchema.CapsKey, "steam,webrtc");
            Console.Out.WriteLine($"LOBBY {lobbyId}");

            var clientId = await WaitForClientProbeAsync(
                adapter,
                timeout.Token,
                timeoutMilliseconds);
            adapter.SetLobbyMemberData(LobbyDataSchema.SteamProbeSeenKey(clientId), "host-seen");
            Console.Out.WriteLine($"STEAM LOBBY PROBE OK client={clientId}");
            return 0;
        }
        finally
        {
            await LeaveLobbyAndStopPumpAsync(steam, lobbyToLeave, timeout, pump);
        }
    }

    public static async Task<int> RunClientAsync(ISteamworksLobbyApi steam, ulong lobbyId, int timeoutMilliseconds)
    {
        using var timeout = new CancellationTokenSource(timeoutMilliseconds);
        var pump = PumpCallbacksAsync(steam, timeout.Token);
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
            RequireLobbyKey(adapter, LobbyDataSchema.ModVersionKey);
            RequireLobbyKey(adapter, LobbyDataSchema.CapsKey);
            var hostId = ulong.Parse(
                RequireLobbyKey(adapter, LobbyDataSchema.HostIdKey),
                CultureInfo.InvariantCulture);
            if (RejectSameSteamAccountClient(steam, hostId))
            {
                return 1;
            }
            RequireLobbyKey(adapter, LobbyDataSchema.SignalingProtocolKey);
            adapter.SetLobbyMemberData(LobbyDataSchema.CapsKey, "steam,webrtc");
            adapter.SetLobbyMemberData(LobbyDataSchema.SteamProbeClientKey, "client-ready");

            await WaitForMemberValueAsync(
                adapter,
                hostId,
                LobbyDataSchema.SteamProbeSeenKey(steam.LocalSteamId),
                timeout.Token,
                timeoutMilliseconds);
            Console.Out.WriteLine("STEAM LOBBY PROBE OK");
            return 0;
        }
        finally
        {
            await LeaveLobbyAndStopPumpAsync(steam, lobbyToLeave, timeout, pump);
        }
    }

    internal static async Task PumpCallbacksAsync(ISteamworksLobbyApi steam, CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            steam.RunCallbacks();
            await Task.Delay(TimeSpan.FromMilliseconds(16), cancellationToken);
        }
    }

    internal static async Task<ulong> WaitForClientProbeAsync(
        ILobbyDataAdapter adapter,
        CancellationToken cancellationToken,
        int timeoutMilliseconds)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            foreach (var member in adapter.LobbyMembers.Where(id => id != adapter.LocalSteamId))
            {
                if (adapter.GetLobbyMemberData(member, LobbyDataSchema.SteamProbeClientKey) is not null)
                {
                    return member;
                }
            }
            await DelayOrTimeoutAsync(
                TimeSpan.FromMilliseconds(100),
                "waiting for a remote client probe",
                adapter,
                timeoutMilliseconds,
                cancellationToken);
        }
        throw CreateTimeout(
            "waiting for a remote client probe",
            adapter,
            timeoutMilliseconds);
    }

    internal static async Task WaitForMemberValueAsync(
        ILobbyDataAdapter adapter,
        ulong memberId,
        string key,
        CancellationToken cancellationToken,
        int timeoutMilliseconds)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            if (adapter.GetLobbyMemberData(memberId, key) is not null) return;
            await DelayOrTimeoutAsync(
                TimeSpan.FromMilliseconds(100),
                $"waiting for member {memberId} key {key}",
                adapter,
                timeoutMilliseconds,
                cancellationToken);
        }
        throw CreateTimeout(
            $"waiting for member {memberId} key {key}",
            adapter,
            timeoutMilliseconds);
    }

    internal static async Task WaitForCompletionAsync(
        Task task,
        string stage,
        ILobbyDataAdapter adapter,
        int timeoutMilliseconds,
        CancellationToken cancellationToken)
    {
        try
        {
            await task.WaitAsync(cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw CreateTimeout(stage, adapter, timeoutMilliseconds);
        }
    }

    internal static string RequireLobbyKey(ILobbyDataAdapter adapter, string key) =>
        adapter.GetLobbyData(key)
        ?? throw new InvalidOperationException($"Required lobby key missing: {key}; lobby={adapter.LobbyId}");

    internal static bool RejectSameSteamAccountClient(ISteamworksLobbyApi steam, ulong hostId)
    {
        if (hostId != steam.LocalSteamId)
        {
            return false;
        }

        Console.Error.WriteLine(
            "Steam lobby smoke client is using the same Steam account as the host. " +
            "Run the client from a different Steam account or machine.");
        return true;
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
            Console.Error.WriteLine(FormatSmokeException(ex));
            return 1;
        }
    }

    internal static string FormatSmokeException(Exception ex)
    {
        if (ex is SteamLobbySmokeTimeoutException timeout)
        {
            return timeout.Message;
        }

        if (ex is OperationCanceledException)
        {
            return "Steam lobby smoke timed out or was canceled before completion. " +
                   "If this happened after LOBBY was printed, start the client with a second Steam account or machine " +
                   "and pass the printed lobby id to the matching client command.";
        }

        if (ex is FileNotFoundException fileNotFound &&
            fileNotFound.FileName?.Contains("Steamworks.NET", StringComparison.OrdinalIgnoreCase) == true)
        {
            return "Steamworks.NET runtime assembly could not be loaded. " +
                   "On Apple Silicon, Steamworks.NET 2024.8.0 NuGet does not provide an osx-arm64 runtime asset; " +
                   "run live smoke on Windows/Linux x64 or under an x64 .NET SDK/Rosetta, " +
                   "or rebuild EchoTest with -p:UseSts2Steamworks=true and " +
                   "-p:Sts2DataDir=<path-to-data_sts2_macos_arm64> so it uses the STS2-bundled Steamworks.NET.dll.";
        }

        if (ex is DllNotFoundException dllNotFound &&
            dllNotFound.Message.Contains("steam_api", StringComparison.OrdinalIgnoreCase))
        {
            return "Steamworks native library could not be loaded. " +
                   "Set STEAMWORKS_SDK_REDIST to the Steamworks SDK redistributable_bin directory " +
                   "and rebuild so libsteam_api.dylib, libsteam_api.so, or steam_api64.dll is copied next to EchoTest.";
        }

        return SanitizeUnexpectedSmokeMessage(ex.Message);
    }

    private static string SanitizeUnexpectedSmokeMessage(string message)
    {
        var sanitized = Regex.Replace(
            message,
            @"(?i)\b(localSteamId|steamId)\s*=\s*\d{15,20}\b",
            "$1=<redacted>");
        sanitized = Regex.Replace(
            sanitized,
            @"(?i)\bSteamID\s*:\s*\d{15,20}\b",
            "SteamID=<redacted>");
        sanitized = Regex.Replace(
            sanitized,
            @"(/Users|/home)/[^\s'""),;]+",
            "<local path>");
        sanitized = Regex.Replace(
            sanitized,
            @"[A-Za-z]:\\Users\\[^\s'""),;]+",
            "<local path>");
        return sanitized;
    }

    internal static int ReadTimeoutMilliseconds(string[] args, int defaultTimeoutMilliseconds)
    {
        for (var i = 0; i < args.Length; i++)
        {
            if (args[i] != "--timeout-ms") continue;
            if (i + 1 >= args.Length)
            {
                throw new ArgumentException("--timeout-ms must be followed by a positive integer number of milliseconds");
            }

            if (int.TryParse(
                    args[i + 1],
                    NumberStyles.None,
                    CultureInfo.InvariantCulture,
                    out var timeoutMilliseconds) &&
                timeoutMilliseconds > 0)
            {
                return timeoutMilliseconds;
            }

            throw new ArgumentException("--timeout-ms must be a positive integer number of milliseconds");
        }

        return defaultTimeoutMilliseconds;
    }

    private static async Task DelayOrTimeoutAsync(
        TimeSpan delay,
        string stage,
        ILobbyDataAdapter adapter,
        int timeoutMilliseconds,
        CancellationToken cancellationToken)
    {
        try
        {
            await Task.Delay(delay, cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw CreateTimeout(stage, adapter, timeoutMilliseconds);
        }
    }

    private static SteamLobbySmokeTimeoutException CreateTimeout(
        string stage,
        ILobbyDataAdapter adapter,
        int timeoutMilliseconds) =>
        new(
            stage,
            timeoutMilliseconds,
            adapter.LobbyId,
            adapter.LocalSteamId,
            "Use a different Steam account or machine for the remote peer, then run the matching client command with the printed LOBBY id.");

    private static async Task IgnoreCancellation(Task task)
    {
        try
        {
            await task;
        }
        catch (OperationCanceledException)
        {
        }
    }

    internal static async Task LeaveLobbyAndStopPumpAsync(
        ISteamworksLobbyApi steam,
        ulong? lobbyId,
        CancellationTokenSource timeout,
        Task pump)
    {
        if (lobbyId.HasValue)
        {
            steam.LeaveLobby(lobbyId.Value);
        }
        timeout.Cancel();
        await IgnoreCancellation(pump);
    }
}

internal sealed class SteamLobbySmokeTimeoutException : TimeoutException
{
    public SteamLobbySmokeTimeoutException(
        string stage,
        int timeoutMilliseconds,
        ulong? lobbyId,
        ulong? localSteamId,
        string hint)
        : base(FormatMessage(stage, timeoutMilliseconds, lobbyId, localSteamId, hint))
    {
        Stage = stage;
        TimeoutMilliseconds = timeoutMilliseconds;
        LobbyId = lobbyId;
        LocalSteamId = localSteamId;
        Hint = hint;
    }

    public string Stage { get; }
    public int TimeoutMilliseconds { get; }
    public ulong? LobbyId { get; }
    public ulong? LocalSteamId { get; }
    public string Hint { get; }

    private static string FormatMessage(
        string stage,
        int timeoutMilliseconds,
        ulong? lobbyId,
        ulong? localSteamId,
        string hint)
    {
        var lobbyPart = lobbyId.HasValue ? $"; lobby={lobbyId.Value}" : "";
        var localPart = localSteamId.HasValue ? "; localSteamId=<redacted>" : "";
        return $"Steam lobby smoke timed out while {stage} after {timeoutMilliseconds}ms{lobbyPart}{localPart}. {hint}";
    }
}

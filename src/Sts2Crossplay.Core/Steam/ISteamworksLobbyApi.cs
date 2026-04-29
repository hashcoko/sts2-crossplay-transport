using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace Sts2Crossplay.EchoTest.Steam;

public interface ISteamworksLobbyApi : IDisposable
{
    bool IsInitialized { get; }
    ulong LocalSteamId { get; }

    string? GetLobbyData(ulong lobbyId, string key);
    bool SetLobbyData(ulong lobbyId, string key, string value);

    IReadOnlyList<ulong> GetLobbyMembers(ulong lobbyId);
    string? GetLobbyMemberData(ulong lobbyId, ulong memberId, string key);
    void SetLobbyMemberData(ulong lobbyId, string key, string value);

    Task<SteamLobbyCreateResult> CreateLobbyAsync(
        SteamLobbyVisibility visibility,
        int maxMembers,
        CancellationToken cancellationToken);

    Task<SteamLobbyJoinResult> JoinLobbyAsync(
        ulong lobbyId,
        CancellationToken cancellationToken);

    void LeaveLobby(ulong lobbyId);
    void RunCallbacks();

    event Action<SteamLobbyDataUpdate>? LobbyDataUpdated;
    event Action<SteamLobbyMemberChange>? LobbyMemberChanged;
}

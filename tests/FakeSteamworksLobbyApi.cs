using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Sts2Crossplay.EchoTest.Steam;

namespace Sts2Crossplay.Tests;

internal sealed class FakeSteamworksLobbyApi : ISteamworksLobbyApi
{
    private readonly Dictionary<ulong, FakeLobby> _lobbies = new();
    private readonly TaskCompletionSource<ulong> _createdLobby =
        new(TaskCreationOptions.RunContinuationsAsynchronously);
    private ulong _nextLobbyId = 1000;

    public FakeSteamworksLobbyApi(ulong localSteamId)
    {
        LocalSteamId = localSteamId;
    }

    public bool IsInitialized { get; set; } = true;
    public ulong LocalSteamId { get; }
    public bool FailSetLobbyData { get; set; }

    public event Action<SteamLobbyDataUpdate>? LobbyDataUpdated;
    public event Action<SteamLobbyMemberChange>? LobbyMemberChanged;

    public ulong CreateLobbyForTest(ulong lobbyId, IEnumerable<ulong> members)
    {
        var lobby = new FakeLobby(lobbyId);
        _lobbies[lobbyId] = lobby;
        foreach (var member in members)
        {
            lobby.MemberData.TryAdd(member, new Dictionary<string, string>());
        }
        return lobbyId;
    }

    public Task<ulong> WaitForCreatedLobbyAsync() => _createdLobby.Task;

    public string? GetLobbyData(ulong lobbyId, string key) =>
        _lobbies.TryGetValue(lobbyId, out var lobby) &&
        lobby.LobbyData.TryGetValue(key, out var value)
            ? value
            : null;

    public bool SetLobbyData(ulong lobbyId, string key, string value)
    {
        if (FailSetLobbyData) return false;
        var lobby = GetLobby(lobbyId);
        lobby.LobbyData[key] = value;
        LobbyDataUpdated?.Invoke(new SteamLobbyDataUpdate(lobbyId, lobbyId, true));
        return true;
    }

    public IReadOnlyList<ulong> GetLobbyMembers(ulong lobbyId) =>
        GetLobby(lobbyId).MemberData.Keys.OrderBy(id => id).ToArray();

    public string? GetLobbyMemberData(ulong lobbyId, ulong memberId, string key)
    {
        var lobby = GetLobby(lobbyId);
        return lobby.MemberData.TryGetValue(memberId, out var values) &&
               values.TryGetValue(key, out var value)
            ? value
            : null;
    }

    public void SetLobbyMemberData(ulong lobbyId, string key, string value)
    {
        SetMemberDataForTest(lobbyId, LocalSteamId, key, value);
    }

    public void SetMemberDataForTest(ulong lobbyId, ulong memberId, string key, string value)
    {
        var lobby = GetLobby(lobbyId);
        if (!lobby.MemberData.ContainsKey(memberId))
        {
            lobby.MemberData[memberId] = new Dictionary<string, string>();
            LobbyMemberChanged?.Invoke(new SteamLobbyMemberChange(
                lobbyId,
                memberId,
                LocalSteamId,
                SteamLobbyMemberChangeKind.Entered));
        }
        lobby.MemberData[memberId][key] = value;
        LobbyDataUpdated?.Invoke(new SteamLobbyDataUpdate(lobbyId, memberId, true));
    }

    public void LeaveMemberForTest(ulong lobbyId, ulong memberId)
    {
        var lobby = GetLobby(lobbyId);
        if (!lobby.MemberData.Remove(memberId)) return;
        LobbyMemberChanged?.Invoke(new SteamLobbyMemberChange(
            lobbyId,
            memberId,
            LocalSteamId,
            SteamLobbyMemberChangeKind.Left));
    }

    public Task<SteamLobbyCreateResult> CreateLobbyAsync(
        SteamLobbyVisibility visibility,
        int maxMembers,
        CancellationToken cancellationToken)
    {
        var lobbyId = _nextLobbyId++;
        CreateLobbyForTest(lobbyId, [LocalSteamId]);
        _createdLobby.TrySetResult(lobbyId);
        return Task.FromResult(new SteamLobbyCreateResult(true, lobbyId, "OK"));
    }

    public Task<SteamLobbyJoinResult> JoinLobbyAsync(
        ulong lobbyId,
        CancellationToken cancellationToken)
    {
        var lobby = GetLobby(lobbyId);
        if (!lobby.MemberData.ContainsKey(LocalSteamId))
        {
            lobby.MemberData[LocalSteamId] = new Dictionary<string, string>();
            LobbyMemberChanged?.Invoke(new SteamLobbyMemberChange(
                lobbyId,
                LocalSteamId,
                LocalSteamId,
                SteamLobbyMemberChangeKind.Entered));
        }
        return Task.FromResult(new SteamLobbyJoinResult(true, lobbyId, "Success"));
    }

    public void LeaveLobby(ulong lobbyId)
    {
        var lobby = GetLobby(lobbyId);
        if (!lobby.MemberData.Remove(LocalSteamId)) return;
        LobbyMemberChanged?.Invoke(new SteamLobbyMemberChange(
            lobbyId,
            LocalSteamId,
            LocalSteamId,
            SteamLobbyMemberChangeKind.Left));
    }

    public void RunCallbacks()
    {
    }

    public void Dispose()
    {
    }

    private FakeLobby GetLobby(ulong lobbyId) =>
        _lobbies.TryGetValue(lobbyId, out var lobby)
            ? lobby
            : throw new InvalidOperationException($"Lobby {lobbyId} does not exist");

    private sealed class FakeLobby
    {
        public FakeLobby(ulong lobbyId)
        {
            LobbyId = lobbyId;
        }

        public ulong LobbyId { get; }
        public Dictionary<string, string> LobbyData { get; } = new();
        public Dictionary<ulong, Dictionary<string, string>> MemberData { get; } = new();
    }
}

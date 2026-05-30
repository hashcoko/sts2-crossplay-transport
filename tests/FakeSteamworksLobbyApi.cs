using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Sts2Crossplay.EchoTest.Steam;

namespace Sts2Crossplay.Tests;

internal sealed class FakeSteamworksLobbyApi : ISteamworksLobbyApi
{
    private readonly Dictionary<ulong, FakeLobby> _lobbies;
    private readonly NextLobbyIdSource _nextLobbyIdSource;
    private readonly EventHub _eventHub;
    private readonly TaskCompletionSource<ulong> _createdLobby =
        new(TaskCreationOptions.RunContinuationsAsynchronously);

    public FakeSteamworksLobbyApi(ulong localSteamId)
        : this(
            localSteamId,
            new Dictionary<ulong, FakeLobby>(),
            new NextLobbyIdSource(),
            new EventHub())
    {
    }

    private FakeSteamworksLobbyApi(
        ulong localSteamId,
        Dictionary<ulong, FakeLobby> lobbies,
        NextLobbyIdSource nextLobbyIdSource,
        EventHub eventHub)
    {
        LocalSteamId = localSteamId;
        _lobbies = lobbies;
        _nextLobbyIdSource = nextLobbyIdSource;
        _eventHub = eventHub;
    }

    public bool IsInitialized { get; set; } = true;
    public ulong LocalSteamId { get; }
    public bool FailSetLobbyData { get; set; }
    public int RunCallbacksCount { get; private set; }
    public SteamLobbyCreateResult? NextCreateLobbyResult { get; set; }
    public SteamLobbyJoinResult? NextJoinLobbyResult { get; set; }
    public List<(ulong LobbyId, ulong MemberId, string Key, string Value)> MemberDataWrites { get; } = new();
    public List<ulong> LeaveLobbyCalls { get; } = new();

    public event Action<SteamLobbyDataUpdate>? LobbyDataUpdated
    {
        add => _eventHub.LobbyDataUpdated += value;
        remove => _eventHub.LobbyDataUpdated -= value;
    }

    public event Action<SteamLobbyMemberChange>? LobbyMemberChanged
    {
        add => _eventHub.LobbyMemberChanged += value;
        remove => _eventHub.LobbyMemberChanged -= value;
    }

    public FakeSteamworksLobbyApi ForLocalSteamId(ulong localSteamId) =>
        new(localSteamId, _lobbies, _nextLobbyIdSource, _eventHub);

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
        _eventHub.Publish(new SteamLobbyDataUpdate(lobbyId, lobbyId, true));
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
            _eventHub.Publish(new SteamLobbyMemberChange(
                lobbyId,
                memberId,
                LocalSteamId,
                SteamLobbyMemberChangeKind.Entered));
        }
        lobby.MemberData[memberId][key] = value;
        MemberDataWrites.Add((lobbyId, memberId, key, value));
        _eventHub.Publish(new SteamLobbyDataUpdate(lobbyId, memberId, true));
    }

    public void LeaveMemberForTest(ulong lobbyId, ulong memberId)
    {
        var lobby = GetLobby(lobbyId);
        if (!lobby.MemberData.Remove(memberId)) return;
        _eventHub.Publish(new SteamLobbyMemberChange(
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
        if (NextCreateLobbyResult is { } result)
        {
            NextCreateLobbyResult = null;
            return Task.FromResult(result);
        }

        var lobbyId = _nextLobbyIdSource.Value++;
        CreateLobbyForTest(lobbyId, [LocalSteamId]);
        _createdLobby.TrySetResult(lobbyId);
        return Task.FromResult(new SteamLobbyCreateResult(true, lobbyId, "OK"));
    }

    public Task<SteamLobbyJoinResult> JoinLobbyAsync(
        ulong lobbyId,
        CancellationToken cancellationToken)
    {
        if (NextJoinLobbyResult is { } result)
        {
            NextJoinLobbyResult = null;
            return Task.FromResult(result);
        }

        var lobby = GetLobby(lobbyId);
        if (!lobby.MemberData.ContainsKey(LocalSteamId))
        {
            lobby.MemberData[LocalSteamId] = new Dictionary<string, string>();
            _eventHub.Publish(new SteamLobbyMemberChange(
                lobbyId,
                LocalSteamId,
                LocalSteamId,
                SteamLobbyMemberChangeKind.Entered));
        }
        return Task.FromResult(new SteamLobbyJoinResult(true, lobbyId, "Success"));
    }

    public void LeaveLobby(ulong lobbyId)
    {
        LeaveLobbyCalls.Add(lobbyId);
        var lobby = GetLobby(lobbyId);
        if (!lobby.MemberData.Remove(LocalSteamId)) return;
        _eventHub.Publish(new SteamLobbyMemberChange(
            lobbyId,
            LocalSteamId,
            LocalSteamId,
            SteamLobbyMemberChangeKind.Left));
    }

    public void RunCallbacks()
    {
        RunCallbacksCount++;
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

    private sealed class NextLobbyIdSource
    {
        public ulong Value = 1000;
    }

    private sealed class EventHub
    {
        public event Action<SteamLobbyDataUpdate>? LobbyDataUpdated;
        public event Action<SteamLobbyMemberChange>? LobbyMemberChanged;

        public void Publish(SteamLobbyDataUpdate update) => LobbyDataUpdated?.Invoke(update);
        public void Publish(SteamLobbyMemberChange change) => LobbyMemberChanged?.Invoke(change);
    }
}

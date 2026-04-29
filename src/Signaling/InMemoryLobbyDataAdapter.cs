using System;
using System.Collections.Generic;

namespace Sts2Crossplay.EchoTest.Signaling;

public sealed class InMemoryLobbyDataAdapter : ILobbyDataAdapter
{
    private readonly InMemoryLobbyState _state;
    private bool _disposed;

    public InMemoryLobbyDataAdapter(InMemoryLobbyState state, ulong localSteamId)
    {
        _state = state;
        LocalSteamId = localSteamId;
        _state.Join(localSteamId);
        _state.LobbyDataUpdated += OnLobbyDataUpdated;
        _state.MemberJoined += OnMemberJoined;
        _state.MemberLeft += OnMemberLeft;
    }

    public ulong LocalSteamId { get; }
    public ulong LobbyId => _state.LobbyId;
    public IEnumerable<ulong> LobbyMembers => _state.Members;

    public event Action<ulong, string, string>? LobbyDataUpdated;
    public event Action<ulong>? MemberJoined;
    public event Action<ulong>? MemberLeft;

    public string? GetLobbyData(string key) => _state.GetLobbyData(key);

    public void SetLobbyData(string key, string value) =>
        _state.SetLobbyData(LocalSteamId, key, value);

    public string? GetLobbyMemberData(ulong memberId, string key) =>
        _state.GetMemberData(memberId, key);

    public void SetLobbyMemberData(string key, string value) =>
        _state.SetMemberData(LocalSteamId, key, value);

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _state.LobbyDataUpdated -= OnLobbyDataUpdated;
        _state.MemberJoined -= OnMemberJoined;
        _state.MemberLeft -= OnMemberLeft;
        _state.Leave(LocalSteamId);
    }

    private void OnLobbyDataUpdated(ulong memberId, string key, string value) =>
        LobbyDataUpdated?.Invoke(memberId, key, value);

    private void OnMemberJoined(ulong memberId)
    {
        if (memberId != LocalSteamId) MemberJoined?.Invoke(memberId);
    }

    private void OnMemberLeft(ulong memberId)
    {
        if (memberId != LocalSteamId) MemberLeft?.Invoke(memberId);
    }
}

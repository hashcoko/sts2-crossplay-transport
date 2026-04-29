using System;
using System.Collections.Generic;
using System.Linq;

namespace Sts2Crossplay.EchoTest.Signaling;

public sealed class InMemoryLobbyState
{
    private readonly Dictionary<string, string> _lobbyData = new();
    private readonly Dictionary<ulong, Dictionary<string, string>> _memberData = new();

    public InMemoryLobbyState(ulong lobbyId)
    {
        LobbyId = lobbyId;
    }

    public ulong LobbyId { get; }
    public IEnumerable<ulong> Members => _memberData.Keys.OrderBy(id => id);

    public event Action<ulong>? MemberJoined;
    public event Action<ulong>? MemberLeft;
    public event Action<ulong, string, string>? LobbyDataUpdated;

    public void Join(ulong memberId)
    {
        if (_memberData.ContainsKey(memberId)) return;
        _memberData[memberId] = new Dictionary<string, string>();
        MemberJoined?.Invoke(memberId);
    }

    public void Leave(ulong memberId)
    {
        if (!_memberData.Remove(memberId)) return;
        MemberLeft?.Invoke(memberId);
    }

    public string? GetLobbyData(string key) =>
        _lobbyData.TryGetValue(key, out var value) ? value : null;

    public void SetLobbyData(ulong writerId, string key, string value)
    {
        _lobbyData[key] = value;
        LobbyDataUpdated?.Invoke(writerId, key, value);
    }

    public string? GetMemberData(ulong memberId, string key) =>
        _memberData.TryGetValue(memberId, out var values) &&
        values.TryGetValue(key, out var value)
            ? value
            : null;

    public void SetMemberData(ulong memberId, string key, string value)
    {
        Join(memberId);
        _memberData[memberId][key] = value;
        LobbyDataUpdated?.Invoke(memberId, key, value);
    }
}

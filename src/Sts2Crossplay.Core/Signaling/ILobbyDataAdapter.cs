using System;
using System.Collections.Generic;

namespace Sts2Crossplay.EchoTest.Signaling;

public interface ILobbyDataAdapter : IDisposable
{
    ulong LocalSteamId { get; }
    ulong LobbyId { get; }
    IEnumerable<ulong> LobbyMembers { get; }

    string? GetLobbyData(string key);
    void SetLobbyData(string key, string value);

    string? GetLobbyMemberData(ulong memberId, string key);
    void SetLobbyMemberData(string key, string value);

    event Action<ulong, string, string>? LobbyDataUpdated;
    event Action<ulong>? MemberJoined;
    event Action<ulong>? MemberLeft;
}

namespace Sts2Crossplay.EchoTest.Steam;

public enum SteamLobbyVisibility
{
    Private,
    FriendsOnly,
    Public,
    Invisible,
}

public enum SteamLobbyMemberChangeKind
{
    Entered,
    Left,
    Disconnected,
    Kicked,
    Banned,
}

public sealed record SteamLobbyCreateResult(bool Success, ulong LobbyId, string Result);

public sealed record SteamLobbyJoinResult(bool Success, ulong LobbyId, string Result);

public sealed record SteamLobbyDataUpdate(ulong LobbyId, ulong MemberId, bool Success);

public sealed record SteamLobbyMemberChange(
    ulong LobbyId,
    ulong MemberId,
    ulong ActorId,
    SteamLobbyMemberChangeKind Kind);

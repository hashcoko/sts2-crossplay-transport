using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Steamworks;

namespace Sts2Crossplay.EchoTest.Steam;

public sealed class SteamworksLobbyApi : ISteamworksLobbyApi
{
    private readonly Callback<LobbyDataUpdate_t> _lobbyDataUpdate;
    private readonly Callback<LobbyChatUpdate_t> _lobbyChatUpdate;
    private readonly CallResult<LobbyCreated_t> _lobbyCreated;
    private readonly CallResult<LobbyEnter_t> _lobbyEnter;
    private bool _disposed;

    public SteamworksLobbyApi()
    {
        IsInitialized = SteamAPI.Init();
        if (!IsInitialized)
        {
            throw new InvalidOperationException(
                "SteamAPI.Init failed; start Steam and provide an app id context");
        }

        LocalSteamId = SteamUser.GetSteamID().m_SteamID;
        _lobbyDataUpdate = Callback<LobbyDataUpdate_t>.Create(OnLobbyDataUpdate);
        _lobbyChatUpdate = Callback<LobbyChatUpdate_t>.Create(OnLobbyChatUpdate);
        _lobbyCreated = CallResult<LobbyCreated_t>.Create();
        _lobbyEnter = CallResult<LobbyEnter_t>.Create();
    }

    public bool IsInitialized { get; }
    public ulong LocalSteamId { get; }

    public event Action<SteamLobbyDataUpdate>? LobbyDataUpdated;
    public event Action<SteamLobbyMemberChange>? LobbyMemberChanged;

    public string? GetLobbyData(ulong lobbyId, string key)
    {
        var value = SteamMatchmaking.GetLobbyData(new CSteamID(lobbyId), key);
        return string.IsNullOrEmpty(value) ? null : value;
    }

    public bool SetLobbyData(ulong lobbyId, string key, string value) =>
        SteamMatchmaking.SetLobbyData(new CSteamID(lobbyId), key, value);

    public IReadOnlyList<ulong> GetLobbyMembers(ulong lobbyId)
    {
        var lobby = new CSteamID(lobbyId);
        var count = SteamMatchmaking.GetNumLobbyMembers(lobby);
        var members = new ulong[count];
        for (var i = 0; i < count; i++)
        {
            members[i] = SteamMatchmaking.GetLobbyMemberByIndex(lobby, i).m_SteamID;
        }
        return members.OrderBy(id => id).ToArray();
    }

    public string? GetLobbyMemberData(ulong lobbyId, ulong memberId, string key)
    {
        var value = SteamMatchmaking.GetLobbyMemberData(
            new CSteamID(lobbyId),
            new CSteamID(memberId),
            key);
        return string.IsNullOrEmpty(value) ? null : value;
    }

    public void SetLobbyMemberData(ulong lobbyId, string key, string value) =>
        SteamMatchmaking.SetLobbyMemberData(new CSteamID(lobbyId), key, value);

    public Task<SteamLobbyCreateResult> CreateLobbyAsync(
        SteamLobbyVisibility visibility,
        int maxMembers,
        CancellationToken cancellationToken)
    {
        var tcs = new TaskCompletionSource<SteamLobbyCreateResult>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var registration = cancellationToken.Register(() => tcs.TrySetCanceled(cancellationToken));
        _ = tcs.Task.ContinueWith(_ => registration.Dispose(), TaskScheduler.Default);
        var call = SteamMatchmaking.CreateLobby(ToSteamLobbyType(visibility), maxMembers);
        _lobbyCreated.Set(call, (result, failed) =>
        {
            var ok = !failed && result.m_eResult == EResult.k_EResultOK;
            tcs.TrySetResult(new SteamLobbyCreateResult(
                ok,
                result.m_ulSteamIDLobby,
                failed ? "IOFailure" : result.m_eResult.ToString()));
        });
        return tcs.Task;
    }

    public Task<SteamLobbyJoinResult> JoinLobbyAsync(
        ulong lobbyId,
        CancellationToken cancellationToken)
    {
        var tcs = new TaskCompletionSource<SteamLobbyJoinResult>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var registration = cancellationToken.Register(() => tcs.TrySetCanceled(cancellationToken));
        _ = tcs.Task.ContinueWith(_ => registration.Dispose(), TaskScheduler.Default);
        var call = SteamMatchmaking.JoinLobby(new CSteamID(lobbyId));
        _lobbyEnter.Set(call, (result, failed) =>
        {
            var response = (EChatRoomEnterResponse)result.m_EChatRoomEnterResponse;
            var ok = !failed && response == EChatRoomEnterResponse.k_EChatRoomEnterResponseSuccess;
            tcs.TrySetResult(new SteamLobbyJoinResult(
                ok,
                result.m_ulSteamIDLobby,
                failed ? "IOFailure" : response.ToString()));
        });
        return tcs.Task;
    }

    public void LeaveLobby(ulong lobbyId) =>
        SteamMatchmaking.LeaveLobby(new CSteamID(lobbyId));

    public void RunCallbacks() => SteamAPI.RunCallbacks();

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _lobbyDataUpdate.Dispose();
        _lobbyChatUpdate.Dispose();
        _lobbyCreated.Dispose();
        _lobbyEnter.Dispose();
        SteamAPI.Shutdown();
    }

    private void OnLobbyDataUpdate(LobbyDataUpdate_t update)
    {
        LobbyDataUpdated?.Invoke(new SteamLobbyDataUpdate(
            update.m_ulSteamIDLobby,
            update.m_ulSteamIDMember,
            update.m_bSuccess != 0));
    }

    private void OnLobbyChatUpdate(LobbyChatUpdate_t update)
    {
        foreach (var kind in DecodeMemberChanges(update.m_rgfChatMemberStateChange))
        {
            LobbyMemberChanged?.Invoke(new SteamLobbyMemberChange(
                update.m_ulSteamIDLobby,
                update.m_ulSteamIDUserChanged,
                update.m_ulSteamIDMakingChange,
                kind));
        }
    }

    private static ELobbyType ToSteamLobbyType(SteamLobbyVisibility visibility) =>
        visibility switch
        {
            SteamLobbyVisibility.Private => ELobbyType.k_ELobbyTypePrivate,
            SteamLobbyVisibility.FriendsOnly => ELobbyType.k_ELobbyTypeFriendsOnly,
            SteamLobbyVisibility.Public => ELobbyType.k_ELobbyTypePublic,
            SteamLobbyVisibility.Invisible => ELobbyType.k_ELobbyTypeInvisible,
            _ => throw new ArgumentOutOfRangeException(nameof(visibility), visibility, null),
        };

    private static IEnumerable<SteamLobbyMemberChangeKind> DecodeMemberChanges(uint flags)
    {
        var state = (EChatMemberStateChange)flags;
        if ((state & EChatMemberStateChange.k_EChatMemberStateChangeEntered) != 0)
            yield return SteamLobbyMemberChangeKind.Entered;
        if ((state & EChatMemberStateChange.k_EChatMemberStateChangeLeft) != 0)
            yield return SteamLobbyMemberChangeKind.Left;
        if ((state & EChatMemberStateChange.k_EChatMemberStateChangeDisconnected) != 0)
            yield return SteamLobbyMemberChangeKind.Disconnected;
        if ((state & EChatMemberStateChange.k_EChatMemberStateChangeKicked) != 0)
            yield return SteamLobbyMemberChangeKind.Kicked;
        if ((state & EChatMemberStateChange.k_EChatMemberStateChangeBanned) != 0)
            yield return SteamLobbyMemberChangeKind.Banned;
    }
}

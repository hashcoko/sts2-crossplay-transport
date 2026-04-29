using System;
using System.Collections.Generic;
using System.Text;
using Sts2Crossplay.EchoTest.Steam;

namespace Sts2Crossplay.EchoTest.Signaling;

public sealed class SteamworksNetLobbyDataAdapter : ILobbyDataAdapter
{
    private readonly ISteamworksLobbyApi _steam;
    private readonly HashSet<string> _observed = new();
    private bool _disposed;

    public SteamworksNetLobbyDataAdapter(ISteamworksLobbyApi steam, ulong lobbyId)
    {
        _steam = steam;
        LobbyId = lobbyId;
        LocalSteamId = steam.LocalSteamId;
        _steam.LobbyDataUpdated += OnLobbyDataUpdated;
        _steam.LobbyMemberChanged += OnLobbyMemberChanged;
    }

    public ulong LocalSteamId { get; }
    public ulong LobbyId { get; }
    public IEnumerable<ulong> LobbyMembers => _steam.GetLobbyMembers(LobbyId);

    public event Action<ulong, string, string>? LobbyDataUpdated;
    public event Action<ulong>? MemberJoined;
    public event Action<ulong>? MemberLeft;

    public string? GetLobbyData(string key) => _steam.GetLobbyData(LobbyId, key);

    public void SetLobbyData(string key, string value)
    {
        LobbyDataSchema.ValidateSteamKeyValue(key, value);
        if (!_steam.SetLobbyData(LobbyId, key, value))
        {
            throw new SteamLobbyDataWriteException(
                LobbyId,
                key,
                Encoding.UTF8.GetByteCount(value),
                "SteamMatchmaking.SetLobbyData returned false");
        }
    }

    public string? GetLobbyMemberData(ulong memberId, string key) =>
        _steam.GetLobbyMemberData(LobbyId, memberId, key);

    public void SetLobbyMemberData(string key, string value)
    {
        LobbyDataSchema.ValidateSteamKeyValue(key, value);
        _steam.SetLobbyMemberData(LobbyId, key, value);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _steam.LobbyDataUpdated -= OnLobbyDataUpdated;
        _steam.LobbyMemberChanged -= OnLobbyMemberChanged;
    }

    private void OnLobbyDataUpdated(SteamLobbyDataUpdate update)
    {
        if (update.LobbyId != LobbyId || !update.Success) return;

        if (update.MemberId == LobbyId)
        {
            foreach (var key in LobbyDataSchema.KnownLobbyKeys())
            {
                var value = _steam.GetLobbyData(LobbyId, key);
                PublishIfChanged(LobbyId, key, value);
            }
            return;
        }

        foreach (var key in LobbyDataSchema.KnownMemberKeysForLocalPeer(LocalSteamId))
        {
            var value = _steam.GetLobbyMemberData(LobbyId, update.MemberId, key);
            PublishIfChanged(update.MemberId, key, value);
        }
    }

    private void OnLobbyMemberChanged(SteamLobbyMemberChange change)
    {
        if (change.LobbyId != LobbyId || change.MemberId == LocalSteamId) return;

        switch (change.Kind)
        {
            case SteamLobbyMemberChangeKind.Entered:
                MemberJoined?.Invoke(change.MemberId);
                break;
            case SteamLobbyMemberChangeKind.Left:
            case SteamLobbyMemberChangeKind.Disconnected:
            case SteamLobbyMemberChangeKind.Kicked:
            case SteamLobbyMemberChangeKind.Banned:
                MemberLeft?.Invoke(change.MemberId);
                break;
        }
    }

    private void PublishIfChanged(ulong memberId, string key, string? value)
    {
        if (value is null) return;
        var token = $"{memberId}:{key}:{value}";
        if (!_observed.Add(token)) return;
        LobbyDataUpdated?.Invoke(memberId, key, value);
    }
}

public sealed class SteamLobbyDataWriteException : InvalidOperationException
{
    public SteamLobbyDataWriteException(ulong lobbyId, string key, int valueBytes, string message)
        : base($"{message}; lobby={lobbyId}; key={key}; valueBytes={valueBytes}")
    {
        LobbyId = lobbyId;
        Key = key;
        ValueBytes = valueBytes;
    }

    public ulong LobbyId { get; }
    public string Key { get; }
    public int ValueBytes { get; }
}

using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace Sts2Crossplay.EchoTest.Signaling;

public sealed class LobbySignalingChannel : IDisposable
{
    private readonly ILobbyDataAdapter _lobby;
    private readonly IPeerConnectionFactory _peerFactory;
    private readonly ulong _remoteSteamId;
    private readonly HashSet<string> _seenRemoteKeys = new();
    private IPeerConnection? _peer;
    private int _candidateSequence;

    public LobbySignalingChannel(
        ILobbyDataAdapter lobby,
        IPeerConnectionFactory peerFactory,
        ulong remoteSteamId)
    {
        _lobby = lobby;
        _peerFactory = peerFactory;
        _remoteSteamId = remoteSteamId;
    }

    public Task<IDataChannel> ConnectAsHostAsync(CancellationToken cancellationToken)
    {
        _peer = _peerFactory.CreatePeerConnection(
            _lobby.LocalSteamId,
            _remoteSteamId,
            isHost: true);
        WirePeerCallbacks();
        _lobby.LobbyDataUpdated += OnLobbyDataUpdated;
        _peer.CreateDataChannel("game");
        _peer.SetLocalDescription("offer");
        ScanRemoteMemberData();
        return _peer.WaitForOpenAsync(cancellationToken);
    }

    public Task<IDataChannel> ConnectAsClientAsync(CancellationToken cancellationToken)
    {
        _peer = _peerFactory.CreatePeerConnection(
            _lobby.LocalSteamId,
            _remoteSteamId,
            isHost: false);
        WirePeerCallbacks();
        _lobby.LobbyDataUpdated += OnLobbyDataUpdated;
        ScanRemoteMemberData();
        return _peer.WaitForOpenAsync(cancellationToken);
    }

    public void Dispose()
    {
        _lobby.LobbyDataUpdated -= OnLobbyDataUpdated;
        _peer?.Dispose();
    }

    private void WirePeerCallbacks()
    {
        if (_peer is null) throw new InvalidOperationException("Peer connection is not created");
        _peer.LocalDescription += (sdp, type) =>
        {
            var key = type == "offer"
                ? LobbyDataSchema.OfferKey(_remoteSteamId)
                : LobbyDataSchema.AnswerKey(_remoteSteamId);
            _lobby.SetLobbyMemberData(key, LobbyDataSchema.EncodeSdp(sdp));
        };
        _peer.LocalCandidate += (candidate, mid) =>
        {
            var seq = Interlocked.Increment(ref _candidateSequence);
            _lobby.SetLobbyMemberData(
                LobbyDataSchema.CandidateKey(_remoteSteamId, seq),
                LobbyDataSchema.EncodeCandidate(candidate, mid));
        };
    }

    private void OnLobbyDataUpdated(ulong memberId, string key, string value)
    {
        if (memberId != _remoteSteamId) return;
        ApplyRemoteKey(key, value);
    }

    private void ScanRemoteMemberData()
    {
        var local = _lobby.LocalSteamId;
        TryApply(LobbyDataSchema.OfferKey(local));
        TryApply(LobbyDataSchema.AnswerKey(local));
        for (var i = 1; i <= LobbyDataSchema.MaxCandidateSequence; i++)
        {
            TryApply(LobbyDataSchema.CandidateKey(local, i));
        }
    }

    private void TryApply(string key)
    {
        var value = _lobby.GetLobbyMemberData(_remoteSteamId, key);
        if (value is not null) ApplyRemoteKey(key, value);
    }

    private void ApplyRemoteKey(string key, string value)
    {
        if (!_seenRemoteKeys.Add(key)) return;
        if (_peer is null) throw new InvalidOperationException("Peer connection is not created");
        var local = _lobby.LocalSteamId;
        if (key == LobbyDataSchema.OfferKey(local))
        {
            _peer.SetRemoteDescription(LobbyDataSchema.DecodeSdp(value), "offer");
        }
        else if (key == LobbyDataSchema.AnswerKey(local))
        {
            _peer.SetRemoteDescription(LobbyDataSchema.DecodeSdp(value), "answer");
        }
        else if (key.StartsWith($"webrtc_cand_for_{local}_", StringComparison.Ordinal))
        {
            var payload = LobbyDataSchema.DecodeCandidate(value);
            _peer.AddRemoteCandidate(payload.Candidate, payload.Mid);
        }
    }
}

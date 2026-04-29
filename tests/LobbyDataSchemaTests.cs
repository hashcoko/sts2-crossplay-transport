using System;
using System.Linq;
using Sts2Crossplay.EchoTest.Signaling;
using Xunit;

namespace Sts2Crossplay.Tests;

public sealed class LobbyDataSchemaTests
{
    [Fact]
    public void BuildsTargetedKeys()
    {
        Assert.Equal("webrtc_offer_for_222", LobbyDataSchema.OfferKey(222));
        Assert.Equal("webrtc_answer_for_111", LobbyDataSchema.AnswerKey(111));
        Assert.Equal("webrtc_cand_for_333_7", LobbyDataSchema.CandidateKey(333, 7));
    }

    [Fact]
    public void EncodesSdpAsBase64Utf8()
    {
        var sdp = "v=0\r\na=mid:0\r\n";
        Assert.Equal(sdp, LobbyDataSchema.DecodeSdp(LobbyDataSchema.EncodeSdp(sdp)));
    }

    [Fact]
    public void EncodesCandidateAsJsonBase64()
    {
        var encoded = LobbyDataSchema.EncodeCandidate("candidate:1 1 UDP 1 127.0.0.1 123 typ host", "0");
        var decoded = LobbyDataSchema.DecodeCandidate(encoded);
        Assert.Equal("candidate:1 1 UDP 1 127.0.0.1 123 typ host", decoded.Candidate);
        Assert.Equal("0", decoded.Mid);
    }

    [Fact]
    public void ValidatesSteamLobbyKeyAndValueByteLimits()
    {
        var value = new string('x', LobbyDataSchema.MaxSteamLobbyValueBytes);

        LobbyDataSchema.ValidateSteamKeyValue("valid_key", value);

        Assert.Throws<ArgumentException>(() =>
            LobbyDataSchema.ValidateSteamKeyValue(new string('k', LobbyDataSchema.MaxSteamLobbyKeyBytes + 1), "v"));
        Assert.Throws<ArgumentException>(() =>
            LobbyDataSchema.ValidateSteamKeyValue("valid_key", new string('x', LobbyDataSchema.MaxSteamLobbyValueBytes + 1)));
    }

    [Fact]
    public void BuildsSteamSmokeProbeKeys()
    {
        Assert.Equal("steam_probe_host", LobbyDataSchema.SteamProbeHostKey);
        Assert.Equal("steam_probe_client", LobbyDataSchema.SteamProbeClientKey);
        Assert.Equal("steam_probe_seen_222", LobbyDataSchema.SteamProbeSeenKey(222));
    }

    [Fact]
    public void EnumeratesKnownSignalingKeysForLocalPeer()
    {
        var keys = LobbyDataSchema.KnownMemberKeysForLocalPeer(222).ToArray();

        Assert.Contains("webrtc_offer_for_222", keys);
        Assert.Contains("webrtc_answer_for_222", keys);
        Assert.Contains("webrtc_cand_for_222_1", keys);
        Assert.Contains("webrtc_cand_for_222_64", keys);
    }
}

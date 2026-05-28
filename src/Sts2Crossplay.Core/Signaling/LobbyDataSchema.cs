using System;
using System.Collections.Generic;
using System.Text;
using System.Text.Json;

namespace Sts2Crossplay.EchoTest.Signaling;

public static class LobbyDataSchema
{
    public const string ModVersionKey = "mod_version";
    public const string CapsKey = "caps";
    public const string PlatformKey = "platform";
    public const string HostIdKey = "host_id";
    public const string SignalingProtocolKey = "signaling_protocol";
    public const string ModVersion = "1";
    public const string SignalingProtocol = "v1";
    public const string WebRtcCaps = "webrtc";
    public const string SteamWebRtcCaps = "steam,webrtc";
    public const string MobileWebRtcCaps = "webrtc-mobile";
    public const string MobilePlatform = "mobile";
    public const int MaxCandidateSequence = 64;
    public const int MaxSteamLobbyKeyBytes = 255;
    public const int MaxSteamLobbyValueBytes = 8192;
    public const string SteamProbeHostKey = "steam_probe_host";
    public const string SteamProbeClientKey = "steam_probe_client";

    public static string OfferKey(ulong targetSteamId) => $"webrtc_offer_for_{targetSteamId}";

    public static string AnswerKey(ulong targetSteamId) => $"webrtc_answer_for_{targetSteamId}";

    public static string CandidateKey(ulong targetSteamId, int sequence) =>
        $"webrtc_cand_for_{targetSteamId}_{sequence}";

    public static string SteamProbeSeenKey(ulong targetSteamId) =>
        $"steam_probe_seen_{targetSteamId}";

    public static IEnumerable<string> KnownLobbyKeys()
    {
        yield return ModVersionKey;
        yield return CapsKey;
        yield return PlatformKey;
        yield return HostIdKey;
        yield return SignalingProtocolKey;
        yield return SteamProbeHostKey;
        yield return SteamProbeClientKey;
    }

    public static IEnumerable<string> KnownMemberKeysForLocalPeer(ulong localSteamId)
    {
        yield return CapsKey;
        yield return SteamProbeClientKey;
        yield return SteamProbeSeenKey(localSteamId);
        yield return OfferKey(localSteamId);
        yield return AnswerKey(localSteamId);
        for (var i = 1; i <= MaxCandidateSequence; i++)
        {
            yield return CandidateKey(localSteamId, i);
        }
    }

    public static void ValidateSteamKeyValue(string key, string value)
    {
        var keyBytes = Encoding.UTF8.GetByteCount(key);
        if (keyBytes == 0 || keyBytes > MaxSteamLobbyKeyBytes)
        {
            throw new ArgumentException(
                $"Steam lobby key must be 1-{MaxSteamLobbyKeyBytes} UTF-8 bytes; got {keyBytes}",
                nameof(key));
        }

        var valueBytes = Encoding.UTF8.GetByteCount(value);
        if (valueBytes > MaxSteamLobbyValueBytes)
        {
            throw new ArgumentException(
                $"Steam lobby value must be at most {MaxSteamLobbyValueBytes} UTF-8 bytes; got {valueBytes}",
                nameof(value));
        }
    }

    public static string EncodeSdp(string sdp) =>
        Convert.ToBase64String(Encoding.UTF8.GetBytes(sdp));

    public static string DecodeSdp(string encoded) =>
        Encoding.UTF8.GetString(Convert.FromBase64String(encoded));

    public static string EncodeCandidate(string candidate, string mid)
    {
        var json = JsonSerializer.Serialize(new CandidatePayload(candidate, mid));
        return Convert.ToBase64String(Encoding.UTF8.GetBytes(json));
    }

    public static CandidatePayload DecodeCandidate(string encoded)
    {
        var json = Encoding.UTF8.GetString(Convert.FromBase64String(encoded));
        return JsonSerializer.Deserialize<CandidatePayload>(json)
            ?? throw new FormatException("Candidate payload was empty");
    }

    public sealed record CandidatePayload(string Candidate, string Mid);
}

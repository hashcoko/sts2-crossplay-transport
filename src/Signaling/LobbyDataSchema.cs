using System;
using System.Text;
using System.Text.Json;

namespace Sts2Crossplay.EchoTest.Signaling;

public static class LobbyDataSchema
{
    public const string ModVersionKey = "mod_version";
    public const string CapsKey = "caps";
    public const string HostIdKey = "host_id";
    public const string SignalingProtocolKey = "signaling_protocol";
    public const string ModVersion = "1";
    public const string SignalingProtocol = "v1";
    public const int MaxCandidateSequence = 64;

    public static string OfferKey(ulong targetSteamId) => $"webrtc_offer_for_{targetSteamId}";

    public static string AnswerKey(ulong targetSteamId) => $"webrtc_answer_for_{targetSteamId}";

    public static string CandidateKey(ulong targetSteamId, int sequence) =>
        $"webrtc_cand_for_{targetSteamId}_{sequence}";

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

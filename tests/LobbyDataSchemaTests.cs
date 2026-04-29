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
}

using System;
using Sts2Crossplay.EchoTest.Signaling;
using Xunit;

namespace Sts2Crossplay.Tests;

public sealed class LobbyCodeCodecTests
{
    [Theory]
    [InlineData(1UL)]
    [InlineData(109775243802150441UL)]
    [InlineData(ulong.MaxValue)]
    public void Encode_round_trips_valid_lobby_ids(ulong lobbyId)
    {
        var code = LobbyCodeCodec.Encode(lobbyId);

        Assert.StartsWith("SP-", code);
        Assert.True(LobbyCodeCodec.TryDecode(code, out var decoded));
        Assert.Equal(lobbyId, decoded);
    }

    [Fact]
    public void Encode_rejects_zero_lobby_id()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => LobbyCodeCodec.Encode(0));
    }

    [Theory]
    [InlineData("")]
    [InlineData("SP-")]
    [InlineData("SP-2222")]
    [InlineData("SP-0000-0000")]
    [InlineData("SP-OOOO")]
    [InlineData("SP-2A2A-2A2B")]
    public void TryDecode_rejects_empty_ambiguous_or_bad_checksum_codes(string code)
    {
        Assert.False(LobbyCodeCodec.TryDecode(code, out var lobbyId));
        Assert.Equal(0UL, lobbyId);
    }

    [Fact]
    public void TryDecode_accepts_lowercase_spaces_and_hyphens()
    {
        var code = LobbyCodeCodec.Encode(109775243802150441UL).ToLowerInvariant();
        var padded = $"  {code.Replace("-", " - ")}  ";

        Assert.True(LobbyCodeCodec.TryDecode(padded, out var lobbyId));
        Assert.Equal(109775243802150441UL, lobbyId);
    }
}

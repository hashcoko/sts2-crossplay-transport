using System;
using System.Globalization;
using System.Text;

namespace Sts2Crossplay.EchoTest.Signaling;

public static class LobbyCodeCodec
{
    private const string Prefix = "SP";
    private const string Alphabet = "23456789ABCDEFGHJKLMNPQRSTUVWXYZ";
    private const int GroupSize = 4;

    public static string Encode(ulong lobbyId)
    {
        if (lobbyId == 0)
        {
            throw new ArgumentOutOfRangeException(nameof(lobbyId), "Lobby id must be non-zero.");
        }

        var payload = EncodeBase32(lobbyId);
        var check = Checksum(payload);
        return Prefix + "-" + Group(payload + check);
    }

    public static bool TryDecode(string? code, out ulong lobbyId)
    {
        lobbyId = 0;
        var normalized = Normalize(code);
        if (normalized.Length <= Prefix.Length + 1)
        {
            return false;
        }

        if (normalized.StartsWith(Prefix, StringComparison.Ordinal))
        {
            normalized = normalized[Prefix.Length..];
        }

        if (normalized.Length < 2)
        {
            return false;
        }

        var payload = normalized[..^1];
        var check = normalized[^1];
        if (Checksum(payload) != check)
        {
            return false;
        }

        return TryDecodeBase32(payload, out lobbyId) && lobbyId != 0;
    }

    private static string Normalize(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return string.Empty;
        }

        var builder = new StringBuilder(value.Length);
        foreach (var raw in value.Trim())
        {
            if (raw == '-' || char.IsWhiteSpace(raw))
            {
                continue;
            }

            builder.Append(char.ToUpper(raw, CultureInfo.InvariantCulture));
        }

        return builder.ToString();
    }

    private static string Group(string value)
    {
        var builder = new StringBuilder(value.Length + value.Length / GroupSize);
        for (var i = 0; i < value.Length; i++)
        {
            if (i > 0 && i % GroupSize == 0)
            {
                builder.Append('-');
            }

            builder.Append(value[i]);
        }

        return builder.ToString();
    }

    private static string EncodeBase32(ulong value)
    {
        Span<char> buffer = stackalloc char[13];
        var index = buffer.Length;
        while (value > 0)
        {
            buffer[--index] = Alphabet[(int)(value & 31)];
            value >>= 5;
        }

        return new string(buffer[index..]);
    }

    private static bool TryDecodeBase32(string payload, out ulong value)
    {
        value = 0;
        foreach (var c in payload)
        {
            var digit = Alphabet.IndexOf(c, StringComparison.Ordinal);
            if (digit < 0)
            {
                value = 0;
                return false;
            }

            if (value > (ulong.MaxValue - (uint)digit) / 32UL)
            {
                value = 0;
                return false;
            }

            value = value * 32UL + (uint)digit;
        }

        return true;
    }

    private static char Checksum(string payload)
    {
        uint acc = 17;
        foreach (var c in payload)
        {
            var digit = Alphabet.IndexOf(c, StringComparison.Ordinal);
            if (digit < 0)
            {
                return '\0';
            }

            acc = (acc * 31u + (uint)digit) % 32u;
        }

        return Alphabet[(int)acc];
    }
}

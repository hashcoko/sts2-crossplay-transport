using System;
using System.Security.Cryptography;
using System.Text;

namespace Sts2Crossplay.EchoTest;

internal static class TurnCredentialSigner
{
    public static string CanonicalPayload(ulong steamId, string nonce, long timestamp)
        => $"{steamId}:{nonce}:{timestamp}";

    public static string Sign(string secret, ulong steamId, string nonce, long timestamp)
    {
        using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(secret));
        var bytes = hmac.ComputeHash(Encoding.UTF8.GetBytes(CanonicalPayload(steamId, nonce, timestamp)));
        return Convert.ToHexString(bytes).ToLowerInvariant();
    }
}

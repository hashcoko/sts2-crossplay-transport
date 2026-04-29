using System.Text.Json.Serialization;

namespace Sts2Crossplay.EchoTest;

internal sealed record TurnCredentialRequest(
    [property: JsonPropertyName("steam_id")] string SteamId,
    [property: JsonPropertyName("nonce")] string Nonce,
    [property: JsonPropertyName("timestamp")] long Timestamp,
    [property: JsonPropertyName("signature")] string Signature);

internal sealed record CloudflareTurnCredentialResponse(
    [property: JsonPropertyName("iceServers")] CloudflareIceServer[] IceServers);

internal sealed record CloudflareIceServer(
    [property: JsonPropertyName("urls")] string[] Urls,
    [property: JsonPropertyName("username")] string? Username = null,
    [property: JsonPropertyName("credential")] string? Credential = null);

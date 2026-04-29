using System;
using System.Net.Http;
using System.Net.Http.Json;
using System.Threading;
using System.Threading.Tasks;

namespace Sts2Crossplay.EchoTest;

internal sealed class TurnCredentialClient
{
    private readonly HttpClient _http;
    private readonly Uri _endpoint;
    private readonly string _sharedSecret;

    public TurnCredentialClient(HttpClient http, Uri workerBaseUri, string sharedSecret)
    {
        _http = http;
        _endpoint = new Uri(workerBaseUri, "/turn-credential");
        _sharedSecret = sharedSecret;
    }

    public async Task<CloudflareTurnCredentialResponse> FetchAsync(
        ulong steamId,
        CancellationToken cancellationToken)
    {
        var nonce = Guid.NewGuid().ToString("N");
        var timestamp = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        var request = new TurnCredentialRequest(
            steamId.ToString(),
            nonce,
            timestamp,
            TurnCredentialSigner.Sign(_sharedSecret, steamId, nonce, timestamp));

        using var response = await _http.PostAsJsonAsync(_endpoint, request, cancellationToken);
        response.EnsureSuccessStatusCode();
        var credentials = await response.Content.ReadFromJsonAsync<CloudflareTurnCredentialResponse>(
            cancellationToken: cancellationToken);
        return credentials ?? throw new InvalidOperationException("TURN credential response was empty");
    }
}

using System;
using System.Collections.Generic;

namespace Sts2Crossplay.EchoTest;

internal static class TurnIceServerFormatter
{
    public static string[] ToLibDataChannelUrls(CloudflareTurnCredentialResponse response)
    {
        var urls = new List<string>();
        foreach (var server in response.IceServers)
        {
            foreach (var url in server.Urls)
            {
                if (url.StartsWith("stun:", StringComparison.OrdinalIgnoreCase))
                {
                    urls.Add(url);
                    continue;
                }
                if (server.Username is null || server.Credential is null)
                {
                    continue;
                }
                urls.Add(EmbedTurnCredentials(url, server.Username, server.Credential));
            }
        }
        return urls.ToArray();
    }

    private static string EmbedTurnCredentials(string url, string username, string credential)
    {
        var schemeEnd = url.IndexOf(':');
        if (schemeEnd <= 0) throw new ArgumentException($"Invalid TURN URL: {url}", nameof(url));
        var scheme = url[..(schemeEnd + 1)];
        var rest = url[(schemeEnd + 1)..];
        var encodedUser = Uri.EscapeDataString(username);
        var encodedCredential = Uri.EscapeDataString(credential);
        return $"{scheme}{encodedUser}:{encodedCredential}@{rest}";
    }
}

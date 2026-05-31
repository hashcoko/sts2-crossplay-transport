using System.Globalization;
using MegaCrit.Sts2.Core.Multiplayer.Game;
using Sts2Crossplay.EchoTest.Signaling;

namespace Sts2Crossplay.Transport.Multiplayer;

public static class MobileLobbyCodeProvider
{
    public static bool TryGetMobileLobbyCode(INetGameService? service, out string code)
    {
        code = string.Empty;
        var raw = service?.GetRawLobbyIdentifier();
        if (!ulong.TryParse(raw, NumberStyles.None, CultureInfo.InvariantCulture, out var rawId)
            || rawId == 0)
        {
            return false;
        }

        code = LobbyCodeCodec.Encode(rawId);
        return true;
    }
}

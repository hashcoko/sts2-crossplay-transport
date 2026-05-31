using System;
using System.IO;
using Xunit;

namespace Sts2Crossplay.Transport.Tests;

public sealed class MobileHostInviteCodeUiSourceTests
{
    [Fact]
    public void CompositeHostPatcher_installs_mobile_code_ui_without_replacing_invite_release()
    {
        var patcher = File.ReadAllText(FindFile("src/Sts2Crossplay.Transport/Patches/CompositeHostPatcher.cs"));
        var ui = File.ReadAllText(FindFile("src/Sts2Crossplay.Transport/Patches/MobileHostInviteCodeUi.cs"));

        Assert.Contains("NInvitePlayersButtonInitializePatch", patcher);
        Assert.Contains("MobileHostInviteCodeUi.Install", patcher);
        Assert.DoesNotContain("NInvitePlayersButton::OnRelease", ui);
    }

    [Fact]
    public void Mobile_host_code_ui_uses_codec_and_does_not_show_raw_lobby_id()
    {
        var ui = File.ReadAllText(FindFile("src/Sts2Crossplay.Transport/Patches/MobileHostInviteCodeUi.cs"));

        Assert.Contains("MobileLobbyCodeProvider.TryGetMobileLobbyCode", ui);
        Assert.Contains("DisplayServer.ClipboardSet(code)", ui);
        Assert.DoesNotContain("GetRawLobbyIdentifier()", ui);
        Assert.DoesNotContain("lobbyId", ui);
    }

    private static string FindFile(string relativePath)
    {
        var current = new DirectoryInfo(AppContext.BaseDirectory);
        while (current != null)
        {
            var candidate = Path.Combine(current.FullName, relativePath);
            if (File.Exists(candidate))
            {
                return candidate;
            }

            current = current.Parent;
        }

        throw new FileNotFoundException(relativePath);
    }
}

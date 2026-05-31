using Godot;
using MegaCrit.Sts2.Core.Multiplayer.Game.Lobby;
using MegaCrit.Sts2.Core.Nodes.Multiplayer;
using Sts2Crossplay.Transport.Multiplayer;

namespace Sts2Crossplay.Transport.Patches;

public static class MobileHostInviteCodeUi
{
    private const string CodeButtonName = "Sts2CrossplayMobileCodeButton";

    public static void Install(NInvitePlayersButton inviteButton, StartRunLobby lobby)
    {
        if (inviteButton.GetNodeOrNull<Button>(CodeButtonName) is not null)
        {
            return;
        }

        var button = new Button
        {
            Name = CodeButtonName,
            Text = "Mobile Code",
            CustomMinimumSize = new Vector2(180, 44),
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
        };
        button.Pressed += () => ShowCodeDialog(inviteButton, lobby);

        var parent = inviteButton.GetParent();
        if (parent == null)
        {
            inviteButton.AddChild(button);
            return;
        }

        parent.AddChild(button);
        parent.MoveChild(button, inviteButton.GetIndex() + 1);
    }

    private static void ShowCodeDialog(Node owner, StartRunLobby lobby)
    {
        var dialog = new AcceptDialog
        {
            Title = "Mobile multiplayer",
        };

        if (MobileLobbyCodeProvider.TryGetMobileLobbyCode(lobby.NetService, out var code))
        {
            DisplayServer.ClipboardSet(code);
            dialog.DialogText = "Mobile code copied to clipboard.\n\n" + code;
        }
        else
        {
            dialog.DialogText = "Mobile code is unavailable for this lobby.";
        }

        dialog.Confirmed += dialog.QueueFree;
        owner.AddChild(dialog);
        dialog.PopupCentered(new Vector2I(460, 220));
    }
}

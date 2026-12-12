using Godot;
using MegaCrit.Sts2.Core.Nodes;

namespace PathRewind;

/// <summary>Minimal in-game confirmation so a misclick cannot rewind the run.</summary>
internal static class ConfirmDialog
{
    public static void Ask(SnapshotMeta meta, bool coop, Action onConfirm, Action onCancel)
    {
        string text =
            $"回溯到该节点之后的状态？\nRewind to this node?\n\n" +
            $"Act {meta.Act + 1} · Floor {meta.Floor} · {meta.PointType}";

        if (coop)
        {
            // The co-op rewind is carried out by re-hosting the checkpoint through the game's own
            // co-op load lobby, so say plainly what the other players will experience.
            text +=
                "\n\n多人模式：将结束当前联机，并以该快照重开房间。\n" +
                "其他玩家会回到主菜单，重新加入你即可继续；他们不需要安装本 Mod。\n" +
                "Co-op: the session restarts from this checkpoint. Other players rejoin you " +
                "with the unmodded game.";
        }

        var dialog = new ConfirmationDialog
        {
            Title = "Path Rewind / 路径回溯",
            DialogText = text,
        };

        dialog.Connect("confirmed", Callable.From(() =>
        {
            dialog.QueueFree();
            onConfirm();
        }));
        dialog.Connect("canceled", Callable.From(() =>
        {
            dialog.QueueFree();
            onCancel();
        }));

        Node parent = NGame.Instance?.RootSceneContainer;
        if (parent == null)
        {
            onCancel();
            return;
        }

        parent.AddChild(dialog);
        dialog.PopupCentered();
    }
}

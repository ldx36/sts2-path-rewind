using Godot;
using MegaCrit.Sts2.Core.Nodes;

namespace PathRewind;

/// <summary>Minimal in-game confirmation so a misclick cannot rewind the run.</summary>
internal static class ConfirmDialog
{
    public static void Ask(SnapshotMeta meta, Action onConfirm, Action onCancel)
    {
        var dialog = new ConfirmationDialog
        {
            Title = "Path Rewind / 路径回溯",
            DialogText =
                $"回溯到该节点之后的状态？\nRewind to this node?\n\n" +
                $"Act {meta.Act + 1} · Floor {meta.Floor} · {meta.PointType}",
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

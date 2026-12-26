using Godot;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Nodes;

namespace PathRewind;

/// <summary>Minimal in-game confirmation so a misclick cannot rewind the run.</summary>
internal static class ConfirmDialog
{
    public static void Ask(SnapshotMeta meta, bool coop, Action onConfirm, Action onCancel)
    {
        // Follow the language the game is currently running in (LocManager.Language is the
        // three-letter code from settings, e.g. "zhs", "zht", "eng", "jpn", ...).
        bool chinese = IsChineseGameLanguage();

        string title;
        string text;
        string confirmText;
        string cancelText;

        if (chinese)
        {
            title = "路径回溯";
            text = $"回溯到该节点，并重新进入这个房间？\n\n第 {meta.Act + 1} 幕 · 第 {meta.Floor} 层 · {meta.PointType}";
            if (coop)
            {
                // The co-op rewind is carried out by re-hosting the checkpoint through the game's own
                // co-op load lobby, so say plainly what the other players will experience.
                text +=
                    "\n\n多人模式：将结束当前联机，并以该快照重开房间。\n" +
                    "其他玩家会回到主菜单，重新加入你即可继续；他们不需要安装本 Mod。";
            }
            confirmText = "回溯";
            cancelText = "取消";
        }
        else
        {
            title = "Path Rewind";
            text = $"Rewind to this node and enter the room again?\n\nAct {meta.Act + 1} · Floor {meta.Floor} · {meta.PointType}";
            if (coop)
            {
                text +=
                    "\n\nCo-op: the current session ends and the room restarts from this checkpoint.\n" +
                    "Other players return to the main menu and can rejoin you; they do not need this mod.";
            }
            confirmText = "Rewind";
            cancelText = "Cancel";
        }

        var dialog = new ConfirmationDialog
        {
            Title = title,
            DialogText = text,
            OkButtonText = confirmText,
            CancelButtonText = cancelText,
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

    /// <summary>True when the game is currently set to a Chinese language (Simplified or Traditional).</summary>
    private static bool IsChineseGameLanguage()
    {
        string language = LocManager.Instance?.Language;
        return !string.IsNullOrEmpty(language) && language.StartsWith("zh", StringComparison.OrdinalIgnoreCase);
    }
}

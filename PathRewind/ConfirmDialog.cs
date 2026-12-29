using Godot;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Nodes;

namespace PathRewind;

/// <summary>
/// In-game dialog for picking what to restore: cancel, the state after leaving the room
/// ("exit room") or the state the room was entered with ("enter room"). A state that has no
/// checkpoint (or cannot be restored in the current mode) is shown disabled.
/// </summary>
internal static class ConfirmDialog
{
    private const string ExitAction = "exit_room";

    public static void Ask(
        SnapshotMeta meta,
        bool coop,
        bool canEnter,
        bool canExit,
        Action onEnter,
        Action onExit,
        Action onCancel)
    {
        // Follow the language the game is currently running in (LocManager.Language is the
        // three-letter code from settings, e.g. "zhs", "zht", "eng", "jpn", ...).
        bool chinese = IsChineseGameLanguage();

        string title;
        string text;
        string enterText;
        string exitText;
        string cancelText;
        string unavailableTip;

        if (chinese)
        {
            title = "路径回溯";
            text = $"选择要回溯到的状态：\n\n第 {meta.Act + 1} 幕 · 第 {meta.Floor} 层 · {meta.PointType}\n\n" +
                   "进房：回到刚进入这个房间时的状态，房间从头开始，奖励重新结算。\n" +
                   "出房：回到离开这个房间之后的状态，奖励已结算，可以直接重新选路。";
            if (coop)
            {
                // The co-op rewind is carried out by re-hosting the checkpoint through the game's own
                // co-op load lobby, so say plainly what the other players will experience.
                text +=
                    "\n\n多人模式：将结束当前联机，并以该快照重开。\n" +
                    "其他玩家会回到主菜单，重新加入你即可继续；他们不需要安装本 Mod。\n" +
                    "多人模式只能回溯到进房状态。";
            }
            enterText = "进房";
            exitText = "出房";
            cancelText = "取消";
            unavailableTip = "这里没有可用的回溯点";
        }
        else
        {
            title = "Path Rewind";
            text = $"Choose the state to rewind to:\n\nAct {meta.Act + 1} · Floor {meta.Floor} · {meta.PointType}\n\n" +
                   "Enter room: the state right when this room was entered - the room starts over from the beginning.\n" +
                   "Exit room: the state right after leaving this room - rewards are kept and a new route can be picked.";
            if (coop)
            {
                text +=
                    "\n\nCo-op: the current session ends and the run restarts from this checkpoint.\n" +
                    "Other players return to the main menu and can rejoin you; they do not need this mod.\n" +
                    "In co-op only the enter-room state can be rewound to.";
            }
            enterText = "Enter room";
            exitText = "Exit room";
            cancelText = "Cancel";
            unavailableTip = "No checkpoint for this state";
        }

        var dialog = new ConfirmationDialog
        {
            Title = title,
            DialogText = text,
            OkButtonText = enterText,
            CancelButtonText = cancelText,
        };

        // "cancel" (left), "exit room" (middle), "enter room" (OK, right).
        Button exitButton = dialog.AddButton(exitText, false, ExitAction);
        exitButton.Disabled = !canExit;
        exitButton.TooltipText = canExit ? "" : unavailableTip;

        Button enterButton = dialog.GetOkButton();
        if (enterButton != null)
        {
            enterButton.Disabled = !canEnter;
            enterButton.TooltipText = canEnter ? "" : unavailableTip;
        }

        bool handled = false;

        void Finish()
        {
            if (handled)
                return;
            handled = true;
            dialog.Hide();
            dialog.QueueFree();
        }

        dialog.Connect("confirmed", Callable.From(() =>
        {
            if (handled)
                return;
            Finish();
            if (canEnter) onEnter();
            else onCancel();
        }));
        dialog.Connect("custom_action", Callable.From<StringName>(action =>
        {
            if (handled || action.ToString() != ExitAction)
                return;
            Finish();
            if (canExit) onExit();
            else onCancel();
        }));
        dialog.Connect("canceled", Callable.From(() =>
        {
            if (handled)
                return;
            Finish();
            onCancel();
        }));
        // Safety net: if the dialog is freed by something else (scene change, run teardown) without
        // going through Finish(), release the caller's "pending" state so nodes stay clickable.
        dialog.TreeExited += () =>
        {
            if (handled)
                return;
            handled = true;
            onCancel();
        };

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

using Godot;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Nodes;

namespace PathRewind;

/// <summary>
/// In-game dialog for picking what to restore, with the buttons laid out left to right as
/// Cancel / Exit room / Enter room. "Enter room" is the state right when the room was entered
/// (the room plays from the start); "Exit room" is the room's own end-of-room state (battle won,
/// rewards/cards not chosen yet - the reward screen). A state that has no checkpoint is disabled.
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
                   "出房：回到这个房间已经打完、奖励（卡牌等）还没选的状态，重新回到房间结束时的奖励界面。";
            if (coop)
            {
                // The co-op rewind is carried out by re-hosting the checkpoint through the game's own
                // co-op load lobby, so say plainly what the other players will experience.
                text +=
                    "\n\n多人模式：将结束当前联机，并以该快照重开。\n" +
                    "其他玩家会回到主菜单，重新加入你即可继续；他们不需要安装本 Mod。";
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
                   "Enter room: the state right when this room was entered - the room starts over from the beginning and rewards are rolled again.\n" +
                   "Exit room: the state after this room was cleared but before its rewards (cards, etc.) were picked - the room's reward screen opens again.";
            if (coop)
            {
                text +=
                    "\n\nCo-op: the current session ends and the run restarts from this checkpoint.\n" +
                    "Other players return to the main menu and can rejoin you; they do not need this mod.";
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

        Button enterButton = dialog.GetOkButton();
        Button cancelButton = dialog.GetCancelButton() ?? FindButtonByText(dialog, cancelText);
        Button exitButton = dialog.AddButton(exitText, false, ExitAction);

        exitButton.Disabled = !canExit;
        exitButton.TooltipText = canExit ? "" : unavailableTip;
        if (enterButton != null)
        {
            enterButton.Disabled = !canEnter;
            enterButton.TooltipText = canEnter ? "" : unavailableTip;
        }

        MainFile.Logger.Info("Rewind dialog buttons: " + DescribeButtons(exitButton));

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

        // Godot puts the buttons in its own order (the added one sits between OK and Cancel), so
        // the button nodes are swapped into the order Cancel / Exit room / Enter room. Everything
        // else stays exactly as the stock dialog built it: AcceptDialog pads the button row with
        // expanding spacers (one on each side of every button), which is what spreads the buttons
        // evenly across the dialog. Those spacers and the buttons' size flags are left untouched.
        LayoutButtons(cancelButton, exitButton, enterButton);

        dialog.PopupCentered();

        // Log the final geometry once the dialog has been sized, to confirm the spread.
        Callable.From(() => LogButtonGeometry(cancelButton, exitButton, enterButton)).CallDeferred();
    }

    /// <summary>
    /// Orders the given buttons left to right in their shared row without touching the row's own
    /// layout: Godot's AcceptDialog wraps every button in expanding spacers, and those spacers are
    /// what give each button its equal share of the dialog width. Only the button nodes are swapped
    /// between the existing button slots (spacers stay in their slots, size flags stay stock).
    /// </summary>
    private static void LayoutButtons(params Button[] order)
    {
        try
        {
            Node row = null;
            foreach (Button button in order)
            {
                if (button == null)
                    return;
                Node parent = button.GetParent();
                if (parent == null)
                    return;
                if (row == null)
                    row = parent;
                else if (!ReferenceEquals(row, parent))
                    return; // Layout differs from what we expect; leave it alone.
            }
            if (row == null)
                return;

            var children = new List<Node>();
            foreach (Node child in row.GetChildren())
                children.Add(child);

            var slots = new List<int>();
            for (int i = 0; i < children.Count; i++)
            {
                if (children[i] is Button)
                    slots.Add(i);
            }
            if (slots.Count != order.Length)
                return; // Button row is not what we expect; leave it alone.

            for (int i = 0; i < order.Length; i++)
                children[slots[i]] = order[i];

            // Re-attach every row child (spacers and buttons) in the final order so each button
            // lands in its slot with the very same spacers on either side as before.
            foreach (Node child in children)
                row.RemoveChild(child);
            foreach (Node child in children)
                row.AddChild(child);
        }
        catch (Exception e)
        {
            MainFile.Logger.Warn($"Could not lay out dialog buttons: {e.Message}");
        }
    }

    private static void LogButtonGeometry(params Button[] order)
    {
        try
        {
            Control rowControl = order.Length > 0 ? order[0]?.GetParent() as Control : null;
            var parts = new List<string>();
            foreach (Button button in order)
            {
                if (button == null)
                    continue;
                parts.Add($"[{button.Text}] x={button.Position.X:0.#} w={button.Size.X:0.#} " +
                          $"(flags={button.SizeFlagsHorizontal}, ratio={button.SizeFlagsStretchRatio:0.##})");
            }
            var rowParts = new List<string>();
            if (order.Length > 0 && order[0]?.GetParent() is Node row)
            {
                foreach (Node child in row.GetChildren())
                    rowParts.Add(child is Button b ? $"[{b.Text}]" : child.GetType().Name);
            }
            MainFile.Logger.Info($"Rewind dialog layout: row w={rowControl?.Size.X ?? 0f} " +
                                 $"x={rowControl?.Position.X ?? 0f} children={string.Join(" ", rowParts)} -> " +
                                 $"{string.Join(" | ", parts)}");
        }
        catch
        {
            // logging only
        }
    }

    private static Button FindButtonByText(Node root, string text)
    {
        try
        {
            foreach (Node node in root.FindChildren("*", "Button", true, false))
            {
                if (node is Button button && button.Text == text)
                    return button;
            }
        }
        catch
        {
            // ignore, the button stays where Godot put it
        }
        return null;
    }

    private static string DescribeButtons(Button anyButton)
    {
        try
        {
            Node row = anyButton?.GetParent();
            if (row == null)
                return "(no button row)";
            var parts = new List<string>();
            foreach (Node child in row.GetChildren())
            {
                if (child is Button button)
                    parts.Add($"[{(button.Disabled ? "disabled" : "enabled")}] {button.Text}");
            }
            return string.Join(" | ", parts);
        }
        catch
        {
            return "(unavailable)";
        }
    }

    /// <summary>True when the game is currently set to a Chinese language (Simplified or Traditional).</summary>
    private static bool IsChineseGameLanguage()
    {
        string language = LocManager.Instance?.Language;
        return !string.IsNullOrEmpty(language) && language.StartsWith("zh", StringComparison.OrdinalIgnoreCase);
    }
}

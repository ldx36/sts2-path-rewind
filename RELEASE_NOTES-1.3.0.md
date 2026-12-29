# Path Rewind / 路径回溯 v1.3.0

修复「重启游戏后第一次打开地图，已走过节点点不动」的问题；确认框改为「取消 / 出房 / 进房」三个按钮（从左到右），可以回溯到房间的进入状态或房间打完、奖励还没选的状态。

## 这一版改了什么

- **修复：重启游戏继续后，已走过节点第一次打开地图时无法点击**（需要重新打开地图或小退再继续）。原因：当前这一局的标识此前只在「地图打开之后」才被缓存，而打开地图时游戏会先遍历所有节点决定谁可点，那会儿标识还是空的，于是全部节点被判为不可点。现在每检查一个节点都会按当前局即时解析标识，并且地图打开后再刷新一次所有节点的状态；重启游戏继续后第一次打开地图就能直接点击。
- **「出房」= 回到这个房间已经打完、奖励（卡牌等）还没选的状态**：也就是战斗结束后的奖励界面。此时游戏自身会在房间里留下存档点（`pre_finished_room` 为标准战斗/事件房间），奖励还没领取、卡牌还没选，可以重新选择奖励后再离开。
  - 流程：战斗胜利 → 显示奖励界面（此时记录「出房」快照）→ 选完奖励离开房间。所以回溯到「出房」就是回到奖励界面，重新挑卡/拿奖励，**不会重复结算**。
  - **多人模式同样可用**：因为「出房」用的就是游戏原生的房间中途存档，联机时房主回溯走的是游戏自带的「继续联机存档」流程重开大厅，未安装本 Mod 的队友也能正常还原并一起回到奖励界面。多人模式下「进房」「出房」都可用（仍只限房主触发）。
  - 营火、商店、宝箱这类游戏本身不保存中途状态的房间没有「出房」快照，这些节点只提供「进房」。
- **「进房」**（与 v1.2.1 相同）：刚进入该节点房间、房间尚未开始的状态。血量、金币、牌组、遗物与随机数都回到进房前，房间从头开始，奖励重新结算。当前站着的节点也可以点「进房」重打刚打完的房间；当前节点也可以点「出房」回到它的奖励界面重选奖励。
- **确认框三个按钮，从左到右：取消 / 出房 / 进房**。没有对应快照的按钮显示为不可用；对话框标题、正文、按钮文字与是否显示多人说明随游戏当前语言切换（中文 / English）。
- **存储**：每局最多保留 120 份快照（每节点 2 份，共 60 个节点）；「出房」快照保存为同目录下的 `..._exit.json`，v1.2.1 留下的「进房」快照继续有效，无需清空存档。（上一版 1.3.0 测试包写出的旧格式「出房」快照会被自动忽略，重新打一次房间即可生成新的。）

## 安装

**手动安装（下载 GitHub 成品包）**

1. 下载本页面的成品 Mod 包 `PathRewind-1.3.0.zip`（每个版本只提供这一个玩家直接可用的成品包）。
2. 打开游戏根目录下的 `mods` 文件夹（若不存在请手动新建）。
3. 将下载的发布包解压至 `mods` 下的独立子文件夹中，例如 `mods\PathRewind\`（压缩包内已含 `PathRewind` 文件夹，解压后为 `mods\PathRewind\PathRewind.dll` 与 `mods\PathRewind\PathRewind.json`）。
4. 启动游戏，在模组列表中确认 `PathRewind` 已显示并启用。

也可以直接在 Steam 创意工坊订阅 **Path Rewind / 路径回溯**。

---

## English

Fixes visited nodes not being clickable the first time the map opened after restarting the game and continuing the run; the confirmation dialog now has three buttons — left to right Cancel / Exit room / Enter room — so a node can be rewound to its room-entry state or to the state where the room is finished but its rewards (cards, etc.) have not been picked yet.

### What changed

- **Fixed: after quitting the game and continuing the run later, visited nodes could not be clicked on the first map open** (you had to reopen the map or save and continue again). The run identity used to be cached only after the map had opened, but the game's own travelability pass runs inside the map open before that, so on a cold start every node was evaluated with an empty id and disabled. The id is now resolved from the current run whenever a node is checked, and node visuals are refreshed once after the map opens, so the first map after a restart is clickable right away.
- **"Exit room" = the state where the room is cleared but its rewards (cards, etc.) have not been picked yet** — the post-combat reward screen. The game itself saves the room at that moment (`pre_finished_room` is a stock combat/event room), with rewards unclaimed and the card not chosen, so you can pick rewards again and then move on.
  - Flow: battle won → reward screen (the "exit room" checkpoint is taken here) → pick rewards and leave. Rewinding to "exit room" puts you back on the reward screen to choose again; rewards are **not** duplicated.
  - **Works in co-op too**: "exit room" is the game's own mid-room save, so a host's rewind re-hosts the run through the stock "continue co-op save" flow, and unmodded clients restore it just like a normal continue. Both "enter room" and "exit room" are available in co-op (host only).
  - Rooms the game never saves mid-way (rest site, shop, treasure) have no "exit room" checkpoint and only offer "enter room".
- **"Enter room"** (same as v1.2.1): the state right before the room started. HP, gold, deck, relics and RNG are back to the pre-room values and the room plays from the beginning with rewards granted again. The node you are standing on can be rewound to "enter room" (replay the room) as well as to "exit room" (back to its reward screen to pick rewards again).
- **Three buttons, left to right: Cancel / Exit room / Enter room.** A button with no checkpoint is shown disabled. Title, body, button labels and the co-op note follow the current game language (Chinese / English).
- **Storage**: up to 120 checkpoints per run (two per node, 60 nodes). Exit checkpoints are stored as `..._exit.json` next to the entry files; v1.2.1 entry checkpoints remain valid, no need to clear anything. (Old-format "exit" checkpoints written by the earlier 1.3.0 test build are ignored automatically; playing the room again writes a new one.)

### Manual install

1. Download `PathRewind-1.3.0.zip` from this release page (each version ships only this one ready-to-use package).
2. Open the game's `mods` folder in the game root directory (create it manually if it does not exist).
3. Extract the package into its own subfolder under `mods`, e.g. `mods\PathRewind\` (the zip already contains the `PathRewind` folder with `PathRewind.dll` and `PathRewind.json`).
4. Launch the game and make sure `PathRewind` is listed and enabled in the mod list.

Or subscribe to **Path Rewind / 路径回溯** on the Steam Workshop.

Requires game v0.115.0 or newer.

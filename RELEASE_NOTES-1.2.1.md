# Path Rewind / 路径回溯 v1.2.1

修复「回溯后进入的是房间结束后的状态」的问题，并让确认框跟随游戏语言。

## 这一版改了什么

- **修复回溯状态错误**：此前快照是在「打开地图」时保存的，而此时房间已经结算完毕，所以回溯后玩家带着该房间的奖励/血量/金币进入房间，房间数据（历史记录、随机数、遭遇池）也是结束后的状态。现在快照改在**进入节点的那一刻**保存——与游戏自身在 `RunManager.EnterMapPointInternal` 里 `SaveManager.SaveRun(null, ...)` 的存档点完全一致：节点已记为已访问，但房间尚未生成。回溯后会以**刚进入房间**的状态重新进入该房间：血量、金币、牌组、遗物、随机数都回到进房前，房间从头开始，不会重复结算奖励。
- **旧快照不再使用**：v1.2.0 及更早保存的快照是房间结束后的状态，本版会忽略它们（快照格式升级为 2）；重新进入节点后会写入新快照。
- **确认框语言跟随游戏语言**：标题、正文与按钮文字按 `LocManager.Language` 选择，简体/繁体中文显示中文，其余语言显示英文。
- 构建脚本：`PathRewind.csproj` 改为通过 `Sts2DataDir` 引用游戏程序集（默认 `E:\steam\steamapps\common\Slay the Spire 2\data_sts2_windows_x86_64`，可用 `-p:Sts2DataDir=` 或环境变量 `STS2_DATA_DIR` 覆盖）。

## 多人

只有房主能回溯；其他玩家**不需要安装本 Mod**，用原版「加入游戏」重进房主即可继续这一局。房主回溯时会用游戏自带的「继续联机存档」流程重开大厅。回溯后以进房前状态重新进入节点房间。

## 安装

**手动安装（下载 GitHub 成品包）**

1. 下载本页面的成品 Mod 包 `PathRewind-1.2.1.zip`（每个版本只提供这一个玩家直接可用的成品包）。
2. 打开游戏根目录下的 `mods` 文件夹（若不存在请手动新建）。
3. 将下载的发布包解压至 `mods` 下的独立子文件夹中，例如 `mods\PathRewind\`（压缩包内已含 `PathRewind` 文件夹，解压后为 `mods\PathRewind\PathRewind.dll` 与 `mods\PathRewind\PathRewind.json`）。
4. 启动游戏，在模组列表中确认 `PathRewind` 已显示并启用。

也可以直接在 Steam 创意工坊订阅 **Path Rewind / 路径回溯**。

## English

Fixes the rewind state bug: snapshots were taken when the map opened (after the room had finished), so a rewound run entered the room with the post-room player state. Snapshots are now captured at room entry — the same moment the game itself saves the run (`SaveManager.SaveRun(null, ...)` in `RunManager.EnterMapPointInternal`, node marked visited, room not yet created) — so rewinding to a node re-enters its room from the start with the pre-room HP, gold, deck, relics and RNG. Rewards are no longer granted twice. Snapshots from v1.2.0 and earlier are ignored (format 2). The confirmation dialog now follows the game's current language. Co-op rewind is host-only; clients do not need the mod.

Manual install: download `PathRewind-1.2.1.zip`, open the game's `mods` folder (create it manually if it does not exist), extract the package into its own subfolder such as `mods\PathRewind\` (the zip already contains the `PathRewind` folder with `PathRewind.dll` and `PathRewind.json`), then launch the game and make sure `PathRewind` is listed and enabled in the mod list.

Requires game v0.115.0 or newer.

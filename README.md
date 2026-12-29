# Path Rewind / 路径回溯 for Slay the Spire 2


《杀戮尖塔2》版的塔1「Path Rewind / 路径回溯」同类 mod：每次进入/离开地图节点时自动保存该节点快照，点击地图上**已走过的节点**即可选择回到**刚进入该节点房间时**（进房）或**离开该节点房间之后**（出房）的状态，重新打这个节点或重新选择路线。

> **适配手机**：作者已验证电脑端与手机端均可运行（PC / mobile verified by the author）。

## 功能

- 每个节点保存两种状态：**进房**（刚进入该节点房间时，进入房间之前）与**出房**（离开该节点房间之后，奖励已结算、回到地图可在该节点重新选路）
- 地图上的已走过节点变为可点击，点击后弹出「取消 / 出房 / 进房」选择框
  - **进房**：回到刚进入该节点房间时的状态；血量、金币、牌组、遗物与随机数都回到进房前，房间按原样从头开始。当前站着的节点也可以点「进房」重打刚结束的房间
  - **出房**：回到离开该节点房间之后的状态；该节点的奖励已保留，可以直接从该节点重新选路（不会重复结算奖励）
  - 没有对应回溯点时该按钮显示为不可用（例如旧版本留下的节点没有「出房」快照，当前节点没有「出房」可选）
- 确认框的语言跟随游戏当前语言（简体/繁体中文显示中文，其余语言显示英文）
- 快照写入游戏官方 `ModStorage` 专用目录，不改动游戏原始存档，不使用全局文件系统
- 每局最多保留 120 份快照（每个节点 2 份），自动清理旧快照
- 多人模式：仅房主可回溯（只能回溯到「进房」状态）；其他玩家无需安装本 Mod，用原版「加入游戏」即可继续
- 无额外依赖，无需前置 mod

## 安装

### Steam 创意工坊（推荐）
订阅 Workshop 上的 **Path Rewind / 路径回溯**（[item 3853732031](https://steamcommunity.com/sharedfiles/filedetails/?id=3853732031)），在游戏内模组列表启用即可。

### 手动安装
1. 下载玩家直接可用的成品 Mod 包：到 [GitHub Releases](https://github.com/ldx36/sts2-path-rewind/releases/latest) 下载 `PathRewind-<版本>.zip`（每个版本只发布这一个成品包）。
2. 打开游戏根目录下的 `mods` 文件夹（若不存在请手动新建）。
3. 将下载的发布包解压至 `mods` 下的独立子文件夹中，例如 `mods\PathRewind\`（压缩包内已含 `PathRewind` 文件夹，直接解压到 `mods` 即得到 `mods\PathRewind\PathRewind.dll` 与 `mods\PathRewind\PathRewind.json`）。
4. 启动游戏，在模组列表中确认 `PathRewind` 已显示并启用。

游戏根目录示例：`C:\Program Files (x86)\Steam\steamapps\common\Slay the Spire 2\`（Steam 库在其它盘时同理，即 `<Steam库>\steamapps\common\Slay the Spire 2\mods\`）。

## 使用方法

1. 启用 mod 并开始一局游戏。
2. 每进入一个地图节点、以及离开房间回到地图时，会自动保存该节点的「进房」/「出房」快照。
3. 在地图上点击任意**已走过**的节点（有回溯点的节点会亮起可点）。
4. 在弹出的选择框中选择：
   - **进房**：回到刚进入该节点房间时的状态，房间从头开始、奖励重新结算；
   - **出房**：回到离开该节点房间之后的状态，奖励已保留，可从该节点重新选路；
   - **取消**：不会有任何变化。

快照位置：游戏为本 mod 分配的官方 `ModStorage` 专用目录（不写入全局用户目录，也不会覆盖游戏原存档）。从 v1.0.1 起使用此位置；旧版写在 `%APPDATA%\SlayTheSpire2\PathRewind` 的快照不会自动迁移。

> 从 v1.2.1 起「进房」快照是进入节点时的进房前状态（v1.2.0 及更早版本留下的快照是房间结束后的状态，会被忽略）。v1.3.0 起同时记录「出房」快照；旧节点如果只有「进房」快照，选择框里的「出房」会显示为不可用。

## 兼容性

- 游戏版本：`v0.115.0` 或更新
- 平台：**电脑与手机均可运行**（作者已验证）
- 多人模式：房主可回溯（仅「进房」）；其他玩家不需要安装本 mod
  - 「出房」回溯只支持单人模式：它以地图房间作为恢复目标，而联机时未安装本 mod 的客户端不认识这种房间，所以多人模式下只提供「进房」

## 从源码构建

需要 .NET 9 SDK。`PathRewind.csproj` 默认从 `E:\steam\steamapps\common\Slay the Spire 2\data_sts2_windows_x86_64` 引用游戏程序集，可用 `-p:Sts2DataDir=<游戏 data 目录>` 或环境变量 `STS2_DATA_DIR` 覆盖：

```bash
dotnet build PathRewind/PathRewind.csproj -c Release
```

产物为 `PathRewind/bin/Release/net9.0/PathRewind.dll`，与 `PathRewind.json` 一起放入游戏 `mods/PathRewind/` 即可。

## 实现说明

- 游戏会把已走过节点设为不可点击，因此本 mod 通过 Harmony 补丁改写 `NMapPoint.get_IsTravelable`，让有回溯点的已走过节点可点击，并在 `NMapPoint.OnRelease` 拦截点击。
- 当前局的身份（`RunState` → runId）在第一次需要时按当前 `RunState` 对象即时解析并缓存，不依赖「打开地图」补丁先执行；同时 `NMapScreen.Open` 的后缀会在打开地图后刷新节点状态。这样重启游戏后继续游戏第一次打开地图时，已走过节点就能立即点击，不需要重新打开地图或小退再继续。
- **进房快照**：在 `SaveManager.SaveRun` 的前缀里捕获——当 `RunManager.EnterMapPointInternal` 以 `SaveRun(null, ...)` 保存「进入节点」这一刻（已写入已访问坐标、尚未生成房间）时，记录同一时刻的 `RunManager.ToSave(null)`，保存为 `a{幕}_r{行}_c{列}.json`。
- **出房快照**：只在地图因结束房间而打开时（`NMapScreen.Open(false)`，不是房间内从顶栏打开的地图）以 `RunManager.ToSave(new MapRoom())` 记录「离开房间后」的状态（该节点已写入地图历史），保存为 `a{幕}_r{行}_c{列}_exit.json`。存档里把 `MapRoom` 作为 `PreFinishedRoom` 写入，读取时再由 `AbstractRoom.FromSerializable` 的前缀还原为 `new MapRoom()`，于是游戏原生的读档路径会重新进入地图房间（站在该节点的地图上），而不是重新生成该节点的房间。
- 回溯时走游戏原生读档路径（`RunState.FromSerializable` → `SetUpSavedSingleplayer` → `NGame.LoadRun`）。
- 快照通过官方 `MegaCrit.Sts2.Core.Modding.ModStorage` API 读写，符合 Workshop 规则第 5 条。

## License

MIT

# 开发文档

本文面向需要自行构建、阅读源码或适配新游戏版本的开发者。玩家说明见 [README](../README.md)，协议与时序分析见[架构白皮书](ARCHITECTURE.md)，其他模组的接入方式见[接入文档](INTEGRATION.md)。

## 环境

- .NET 9 SDK
- 《杀戮尖塔2》`0.114.0` 自带的三个托管程序集：`sts2.dll`、`GodotSharp.dll`、`0Harmony.dll`。它们仅用作编译引用，不会复制到模组目录。位置如下：

| 平台 | 目录 |
| --- | --- |
| Windows | 游戏目录下的 `data_sts2_windows_x86_64` 一类文件夹 |
| macOS | `SlayTheSpire2.app/Contents/Resources/data_sts2_macos_arm64`（Intel 机型为 `_x86_64`） |

## 构建

任意平台：

```bash
dotnet build src/HostResync.csproj -c Release -p:GameDataDir="<托管程序集目录>" -o .build
```

产物为 `.build/HostResync.dll`，与 `assets/HostResync.json` 一同放入游戏的 `mods/HostResync/` 即可。不传 `GameDataDir` 时，依次使用环境变量 `STS2_DATA_DIR` 和仓库里的 `refs/<目标版本>/`；都找不到 `sts2.dll` 时构建会直接报错并提示指定方法。

macOS 上可以用脚本一步完成构建与部署（部署前请先关闭游戏）：

```bash
./tools/build_and_deploy.sh
```

| 环境变量 | 说明 |
| --- | --- |
| `HOSTRESYNC_DEPLOY=0` | 只构建到 `dist/`，不部署到游戏目录 |
| `STS2_GAME_APP` | 游戏的 `SlayTheSpire2.app`，默认是 Steam 的默认安装位置 |
| `STS2_DATA_DIR` | 编译引用目录。未设置时先用仓库里的 `refs/<目标版本>/`，没有再用游戏自带的托管程序集目录 |

`refs/<目标版本>/` 是可选的、不入库的目录，放目标版本的三个程序集，用来固定编译引用；部署脚本更新游戏内的 `mods/HostResync/` 时，会自动保留已存在的 `host_resync.jsonc` 设置文件。

发布包仅包含 `HostResync.json` 和 `HostResync.dll`，不带 PCK。

## 目录结构

| 位置 | 内容 |
| --- | --- |
| `src/ModEntry.cs` | 入口：加载本机设置、初始化反射表、核对原版拷贝指纹、统一挂载补丁并输出各功能可用性 |
| `src/Infrastructure/` | 功能分档枚举与降级开关 `Features`、补丁声明特性 `ResyncPatchAttribute` 与注册器 `PatchCatalog`、异常隔离边界 `Guard`、按帧等待工具 `Frames` |
| `src/Vanilla/` | 全部原版私有成员访问入口 `VanillaAccess` 与强类型封装 `VanillaField<T>`、原版流程 IL 指纹守卫 `VanillaCopyGuard` |
| `src/Session/` | 单次联机连接生命周期 `ResyncSession` 与 `ResyncRuntime`、房主 / 客机角色、设置 `ResyncSettings`、熔断计数 `Breaker`、串行操作队列 `OperationQueue`、进房轮次标识 `SyncRound` |
| `src/Net/` | 单一网络信封消息 `ResyncPacket`、13 种载荷定义 `Payloads` 与按类型分发的通道 `ResyncChannel` |
| `src/Gate/` | 消息总线入口过滤器框架 `InboundGate` 与隔离旧局消息的围栏 `Fence` |
| `src/Divergence/` | 不同步事件汇流与恢复选档器 `DivergenceRouter` |
| `src/RoomSync/` | 进房状态校准：房主侧 `HostRoomSync`、客机侧 `ClientRoomSync`、房间外异步结算等待 `PendingEffects` / `RoomSettling`、分段指纹比对 `PlayerFingerprint` |
| `src/CatchUp/` | 战斗内单人追帧：录像可用性跟踪 `ReplayTap`、房主侧调度 `HostCatchUp`、校验和连续核对 `HostVerifier`、重放请求去重 `RequestDeduplicator`、客机侧重建与回放 `ClientCatchUp` / `ReplayFeeder`、实时尾部暂存 `TailHold`、倍速控制 `Acceleration` |
| `src/Reload/` | 全员不断线回档：房主侧 `HostReload`、客机侧 `ClientReload`、内存存档缓存 `HostSaveCache` |
| `src/Rebuild/` | 单人追帧与不断线回档共用的无断线拆局 `RunTeardown`、局对象重建 `RunRebuilder`、残留处理器清扫 `HandlerSweeper`、不可恢复退局 `RunRecovery` |
| `src/Compat/` | 供其他模组同步额外运行期状态的无依赖反射发现器 `Contributors` |
| `src/Ui/` | 拆局重建期间的画面定格遮罩 `FreezeOverlay`、顶部提示 `Notice`、无 `NRun` 过渡期的网络轮询泵 `NetPump`、中英文案 `Texts` |
| `src/Patches/` | 全部 Harmony 补丁类，只做条件判断与转发，不含业务逻辑 |
| `assets/HostResync.json` | 模组清单 |
| `examples/` | 示例设置文件 `host_resync.jsonc` 与供其他模组复制的贡献者样板 `HostResyncContributorExample.cs` |
| `tools/build_and_deploy.sh` | macOS 构建与部署脚本 |

## 设计约定

- **补丁零业务逻辑**：`src/Patches/` 中所有补丁只做参数提取与调用转发，统一包裹在 `Guard.Run` 中，本模组内部异常不会打断原版调用栈。
- **按功能分档独立降级**：每个补丁与反射字段都归属到 `Core`、`RoomSync`、`Rebuild`、`CatchUp`、`Reload` 五个功能模块之一。启动时任何一项解析失败，仅自动停用对应模块及其下游依赖，其余功能继续运行。
- **单信封网络协议**：原版按类名排序为所有 `INetMessage` 分配单字节编号。本模组只注册一个 `ResyncPacket` 信封，在信封内部封装协议版本与 13 种载荷，将对原版消息编号表的影响降到最小，并在收到未知协议版本时只记警告、不抛异常。
- **总线入口统一拦截**：`InboundGate` 挂接在 `NetMessageBus.SendMessageToAllHandlers` 入口（位于房主转发之后、原版缓冲与处理器之前），平时不装过滤器直接放行；追帧、校验、去重与回档围栏都以短生命周期过滤器挂入，跨拆局与重建依然生效。
- **本机拆局重建严格串行**：单台机器上的追帧与回档全部经 `OperationQueue` 串行执行；若追帧中途升级为全员回档，追帧在 `Launch` 前安全中止并将定格画面无缝移交给回档流程。
- **不碰磁盘存档**：不断线回档只读取战斗录像起点的内存快照或 `HostSaveCache` 最近一次写入的内存副本，绝不改写玩家磁盘上的联机存档。

## 三级恢复流程

### 1. 进房状态校准（RoomSync）

- 保持原版 `StartSync` 不变，仅在全员握手生效时接管 `WaitForSync`。
- 各端先通过 `RoomSettling.Settle` 等待尚未执行完的商店、奖励、休息处、宝箱与事件异步任务落地。
- 房主保留各客机自行上报的图鉴解锁进度（`Discovered*`），其余玩家状态、随机数与共享遗物袋全部以房主结算后的快照打包为 `RoomSnapshot` 下发，并附带由当前幕、层、已访问坐标数与同格已进房间数算出的 `SyncRound`。
- 客机校验 `SyncRound` 一致后更新其他玩家镜像、随机数与共享遗物袋，但保留本机玩家实例不变（避免静默替换破坏已绑定的顶栏、遗物栏与药水栏节点），随后向房主回报自身状态指纹 `RoomReport`。
- 房主分段比对客机回报的 `PlayerFingerprint`：一旦发现某名客机自身状态与房主不一致，等待房间切换落定后立即触发修复——进入了常规战斗则单独追帧该客机，处于非战斗房间则发起全员不断线回档。

### 2. 战斗内单人追帧（CatchUp）

- **前提检查**：当前战斗进行中、战斗录像开启、录像来自最近一次 `EnterMapPointInternal` 的 `RecordInitialState`、此后只进过 1 个房间，且本场未发生过不可录制动作异常。
- **安全时机**：房主等待最多 5 秒，确认处于出牌阶段、尚未全员结束回合、目标客机队列无挂起选择且房主未在等待其选择；超时则直接转入不断线回档。
- **客机追赶**：客机收到 `CatchUpStart` 后立即安装 `TailHold` 将后续到达的实时网络事件排入录像尾部，截取当前画面定格并拉高 `Engine.TimeScale`；随后无断线拆掉旧局、发送 `EpochAck`、按录像起点重建战斗并快进各项动作与选择计数器，由 `ReplayFeeder` 连续回放历史与尾部事件。
- **实时选择提前出口**：回放途中若遇到本机尚未发出过且流中尚无结果的实时选牌或选遗物，立即撤去定格画面与倍速让玩家正常选择，流中剩余事件在后台继续喂完。
- **连续校验交接**：收到 `EpochAck` 后，`HostVerifier` 从录像起始校验和编号开始逐条比对客机上报的校验和；客机宣告 `CaughtUp` 后还需连续匹配 3 条校验和并追平房主最新编号，才交还原版校验器。任一步失败或超过 15 秒超时即中止追帧并转入全员不断线回档。

### 3. 全员不断线回档（Reload）

- 战斗内优先使用当前战斗录像的入口快照，其余场景使用 `HostSaveCache` 缓存的最近一次联机存档内存副本。
- 房主对所有客机立起 `Fence` 围栏丢弃旧局消息，执行无断线拆局后广播 `ReloadStart`，再按原版「继续游戏」流程本地重建。
- 客机在 `ReloadStart` 处理器内同步让出可能正在运行的追帧、对其他客机立起围栏并立即开启原版消息缓冲（保护房主随后发来的新局消息），随后拆局、回复 `EpochAck` 并本地重建。
- 房主每收到一名客机的 `EpochAck` 就撤除其围栏并广播 `FenceLifted`；新大厅创建完成后立即对照底层 `ConnectedPeers` 补报拆局窗口内掉线的客机，15 秒未确认的静默客机则主动断开并清掉围栏，确保新局首次进房同步绝不死锁。

## 补丁清单

共 18 个补丁类、30 个目标方法。可跳过原方法的前缀统一设为 `Priority.Low`；启动时自动检查与其他模组共享的目标方法，若有其他模组的前缀排在本模组的跳过型前缀之后，会在日志中明确点名提示。

| 补丁 ID | 目标方法 | 类型 | 所属功能 | 是否可跳过原方法 |
| --- | --- | --- | --- | --- |
| `Lifecycle.InitializeShared` | `RunManager.InitializeShared` | 前缀、后缀 | Core | 否 |
| `Lifecycle.CleanUp` | `RunManager.CleanUp` | 前缀 | Core | 否 |
| `Gate.SendMessageToAllHandlers` | `NetMessageBus.SendMessageToAllHandlers` | 前缀 | Core | 过滤器认领消息时 |
| `Divergence.CompareChecksums` | `ChecksumTracker.CompareChecksums` | 前缀 | Core | 校验不一致且由本模组接管时 |
| `RoomSync.StartSync` | `CombatStateSynchronizer.StartSync` | 前缀 | RoomSync | 否 |
| `RoomSync.WaitForSync` | `CombatStateSynchronizer.WaitForSync` | 前缀 | RoomSync | 本模组接管进房校准时 |
| `RoomSync.PendingEffectHandlers` | 4 个战斗外同步器的 7 个远端消息处理方法 | 前缀、Finalizer | RoomSync（可选） | 否 |
| `RoomSync.RunSafely` | `TaskHelper.RunSafely(Task)` | 后缀 | RoomSync（可选） | 否 |
| `CatchUp.RecordInitialState` | `CombatReplayWriter.RecordInitialState` | 后缀 | CatchUp | 否 |
| `CatchUp.RecordGameAction` | `CombatReplayWriter.RecordGameAction` | Finalizer | CatchUp | 否 |
| `CatchUp.ReplayLocalChoices` | `CardSelectCmd.ShouldSelectLocalCard`、`RelicSelectCmd.ShouldSelectLocalRelic` | 前缀 | CatchUp | 追帧期间且选择属于历史记录时 |
| `CatchUp.LocalRequests` | `ActionQueueSynchronizer.RequestEnqueue` | 前缀 | CatchUp | 追帧定格期间本机发起的非就绪动作 |
| `CatchUp.MuteSfx` | `SfxCmd.Play`、`SfxCmd.PlayLoop` 全部重载 | 前缀 | CatchUp（可选） | 追帧倍速期间 |
| `CatchUp.SavePrefs` | `PrefsSaveManager.SavePrefs` | 前缀、Finalizer | CatchUp | 否 |
| `Rebuild.KeepConnection` | `NetHostGameService.Disconnect`、`NetClientGameService.Disconnect` | 前缀 | Rebuild | 仅在 `NoDisconnectScope` 拆局作用域内 |
| `Reload.SaveCache` | `RunSaveManager.SaveRun(SerializableRun, bool)` | 前缀 | Reload | 否 |
| `Reload.SaveCacheOnLoad` | `RunManager.SetUpSavedMultiplayer` | 前缀 | Reload（可选） | 否 |
| `Reload.SaveCacheOnNewRun` | `RunManager.SetUpNewMultiplayer` | 前缀 | Reload（可选） | 否 |

**不要修改 `ResyncPacket` 的类名与命名空间。** 原版按完整类型名排序分配联机消息编号，改名会导致联机消息表错位。

## 私有成员与原版拷贝守卫

全部反射访问集中在 `src/Vanilla/VanillaAccess.cs` 中，启动时一次性校验：

| 原版成员 | 所属功能 | 用途 |
| --- | --- | --- |
| `CombatReplayWriter._replay` | CatchUp | 读取当前战斗录制对象 |
| `CombatStateSynchronizer._syncData / _rngSet / _sharedRelicGrabBag / _syncCompletionSource / _hasSentRngSet / _runState / _runLobby` | RoomSync | 进房校准读取上报数据并在轮末复位 |
| `ChecksumTracker.TrackedChecksum.data / context` | Core | 读取分歧时刻的校验和编号与上下文 |
| `ChecksumTracker._queuedRemoteChecksums`、`QueuedRemoteChecksum.senderId` | CatchUp | 进入单人追帧时清理目标客机排队的旧校验和 |
| `NetHostGameService._messageBus`、`NetClientGameService._messageBus` | Core | 定位当前会话的 `NetMessageBus` |
| `NetMessageBus._messageHandlers`、`CallbackPair.originalHandler` | Rebuild | 拆局后清扫未注销的局内消息处理器 |
| `ActionQueueSet._actionQueues`、`ActionQueue.ownerId / actions` | CatchUp | 只读检查目标客机是否有挂起的选择动作 |
| `PlayerChoiceSynchronizer._receivedChoices`、`ReceivedChoice.senderId / completionSource` | CatchUp | 只读检查房主是否正在等待目标客机的选择结果 |
| `RunLobby.OnDisconnectedFromClientAsHost(ulong, NetErrorInfo)` | Rebuild | 重建完成后对拆局窗口内掉线的客机补走原版离场流程 |

`VanillaCopyGuard` 记录了 4 处复刻原版流程的方法 IL 指纹（异步方法取状态机 `MoveNext`），游戏更新导致原版步骤变化时会在启动日志打印 `[VanillaCopyGuard] DRIFT`：

| 原版方法 | 复刻位置 |
| --- | --- |
| `CombatStateSynchronizer.WaitForSync` | `src/RoomSync/VanillaRoomSync.cs`、`RoomSyncAccess.EndRound` |
| `NMultiplayerTest.RunReplay` | `src/CatchUp/ReplayFeeder.cs`、`src/Rebuild/RunRebuilder.cs` |
| `NMultiplayerLoadGameScreen.StartRun` | `src/Rebuild/RunRebuilder.cs` |
| `RunManager.CleanUp` | `src/Rebuild/RunTeardown.cs` |

## 发布

1. 同步修改 `src/HostResync.csproj` 的 `Version` 与 `assets/HostResync.json` 的 `version`，并在 [CHANGELOG](../CHANGELOG.md) 中记录。
2. 执行 `./tools/build_and_deploy.sh`（或设置 `HOSTRESYNC_DEPLOY=0`）完成 Release 构建，确认 0 警告 0 错误，并在游戏启动日志中核对补丁与拷贝守卫报告。
3. 将 `HostResync.json` 和 `HostResync.dll` 放入名为 `HostResync` 的文件夹，整个文件夹打包为 zip。

## 适配新游戏版本

1. 替换新版 `sts2.dll`、`GodotSharp.dll`、`0Harmony.dll`，更新 `src/HostResync.csproj` 的 `HostResyncSts2Target`、`tools/build_and_deploy.sh` 的 `TARGET` 以及 `assets/HostResync.json` 的 `min_game_version`。
2. 编译并在无界面或窗口模式下启动一次游戏，检查日志中以 `[HostResync]` 开头的启动报告：
   - 是否所有补丁均成功应用（`Applied 18/18 patches`）；
   - 是否有 `Feature <X> is disabled` 提示某个私有字段改名或签名变化；
   - 是否有 `[VanillaCopyGuard] DRIFT` 提示上述 4 个原版方法内部逻辑变动。
3. 若出现 `[VanillaCopyGuard] DRIFT`，反编译新版对应原版方法，逐行核对拆局同步器清理、读档重建顺序、战斗回放喂入节奏与进房同步复位步骤后再更新 `VanillaCopyGuard.cs` 中的指纹哈希。

# 架构与协议白皮书

[README](../README.md) · [开发文档](DEVELOPMENT.md) · [接入文档](INTEGRATION.md)

本文面向架构审阅者与深度开发者，系统阐述 `HostResync` 如何建立在《杀戮尖塔2》（`v0.114.0`）原版联机架构之上，在**不中断底层传输连接、不改写磁盘存档、不侵入其他模组类型**的前提下，实现多级联机数据不同步的检测、隔离与自愈。

---

## 1. 系统分层与模块依赖

整个模组按职责划分为六个严格单向依赖的层次，所有 Harmony 补丁集中于最外层转发，原版私有成员反射集中于最底层收口：

```mermaid
flowchart LR
    subgraph L1["补丁转发层 (Patches)"]
        P["18 个零逻辑补丁类<br/>30 个目标方法"]
    end

    subgraph L2["会话与分流层 (Session / Divergence)"]
        RT["ResyncRuntime / ResyncSession"]
        DR["DivergenceRouter"]
        OQ["OperationQueue · Breaker"]
    end

    subgraph L3["三级恢复业务层"]
        TA["Tier A · RoomSync<br/>进房状态校准"]
        TB["Tier B · CatchUp<br/>单人追帧与自证"]
        TC["Tier C · Reload<br/>全员不断线回档"]
    end

    subgraph L4["共享基础设施与门禁"]
        RB["Rebuild<br/>RunTeardown · RunRebuilder · HandlerSweeper"]
        GT["Gate<br/>InboundGate · Fence"]
        NET["Net<br/>ResyncPacket · ResyncChannel"]
        CP["Compat · Ui<br/>Contributors · FreezeOverlay · NetPump"]
    end

    subgraph L5["原版适配与自检层 (Vanilla / Infrastructure)"]
        VA["VanillaAccess · VanillaField"]
        VG["VanillaCopyGuard (IL SHA-256)"]
        PC["PatchCatalog · Features · Guard"]
    end

    P --> RT
    P --> GT
    P --> DR
    RT --> TA
    RT --> TB
    RT --> TC
    DR --> TB
    DR --> TC
    TA --> NET
    TB --> RB
    TB --> GT
    TB --> NET
    TC --> RB
    TC --> GT
    TC --> NET
    RB --> CP
    TA --> VA
    TB --> VA
    TC --> VA
    RB --> VA
    P -. "启动自检与降级" .-> PC
    VA -. "版本漂移哨兵" .-> VG
```

---

## 2. 单信封多路复用线协议（Wire Protocol v1）

原版 `MessageTypes` 启动时将所有实现 `INetMessage` 的类型按名称排序分配单字节（`0..255`）编号。为将对原版消息编号表的扰动降至最低，本模组仅向原版注册唯一消息类型 `HostResync.Net.ResyncPacket`：

```text
+--------------------+--------------------+----------------------------------------+
| ProtocolVersion    | PacketKind         | Payload Body                           |
| 1 byte (0x01)      | 1 byte (1..13)     | Variable-length IPacketSerializable    |
+--------------------+--------------------+----------------------------------------+
```

* **传输通道属性**：`Mode = NetTransferMode.Reliable`（可靠有序）、`ShouldBroadcast = false`（由逻辑显式定向或全员发送）、`ShouldBuffer = false`（**永不被原版缓冲阻断**，确保拆局与重建期间控制流持续可达）。
* **协议版本隔离**：反序列化阶段若 `SenderProtocol != ProtocolVersion`，直接安静返回空载荷并由通道记警告，避免旧端/新端混联时抛出反序列化异常。

### 载荷总表（`PacketKind`）

| 编号 | 名称 | 方向 | 所属阶段 | 语义与关键字段 |
| --- | --- | --- | --- | --- |
| `1` | `Hello` | Client ↔ Host | 握手 | 携带 `ModVersion`，宣告本端版本 |
| `2` | `Welcome` | Host → Client | 握手 | 确认版本一致，下发房主权威 `ResyncSettings`（已按房主可用 `Feature` 裁剪） |
| `3` | `RoomSnapshot` | Host → All | Tier A | 携带 `SyncRound`、房主结算后的全员 `SerializablePlayer`、`Rng` 与 `SharedRelics` |
| `4` | `RoomReport` | Client → Host | Tier A | 客机回报自身 `SerializablePlayer` 供房主分段指纹比对 |
| `5` | `CatchUpStart` | Host → Client X | Tier B | 携带 `Epoch`、裁剪校验和后的 `CombatReplay`、外部模组 `Contributions` |
| `6` | `EpochAck` | Client → Host | Tier B / C | **因果分界点**：此包之前的所有上行包属于旧时间线，之后属于新时间线 |
| `7` | `EchoChoice` | Host → Client X | Tier B | 回传“录像复制后、收到 `EpochAck` 前”抵达房主的客机自身选择结果 |
| `8` | `CatchUpAbort` | Host → Client X | Tier B | 通知客机中止当前追帧，准备承接随后的 `ReloadStart` |
| `9` | `CaughtUp` | Client X → Host | Tier B | 宣告追帧流已排空并切回实时，携带 `NextChecksumId` 开启宽限期核对 |
| `10` | `ReloadStart` | Host → All | Tier C | 携带 `Epoch`、权威 `SerializableRun`、预期玩家列表 `Players`、`Contributions` |
| `11` | `FenceLifted` | Host → All | Tier C | 通知全员指定 `PeerId` 已确认进入新纪元，可撤除其消息围栏 |
| `12` | `Degraded` | Host → All | Tier D | 通知全员本局熔断停用自动修复，后续分歧回归原版处理 |
| `13` | `RoomSyncSkipped` | Host → Client | Tier A | 当房间未全员握手时通知已握手客机本轮按原版规则放行，消除 10s 等待 |

---

## 3. 核心协议时序

### 3.1 Tier B：战斗内单客机追帧与自证交接

当客机 X 在常规战斗中校验和与房主不一致时，房主与其余客机继续运行，只有客机 X 执行隔离重建与高速追帧：

```mermaid
sequenceDiagram
    participant H as Host (权威端)
    participant X as Client X (分歧客机)
    participant Y as Client Y (正常队友)

    Note over H,Y: 战斗进行中，Y 持续正常出牌
    X->>H: ChecksumDataMessage (校验和不一致)
    H->>H: DivergenceRouter → 等待安全时机 (≤5s)<br/>安装 HostVerifier & RequestDeduplicator<br/>复制 CombatReplay + CaptureAll()
    H->>X: CatchUpStart(Epoch, Replay, Contributions)

    rect rgb(235, 245, 255)
        Note over X: 同步拦截 (Packet Handler 内)<br/>1. 安装 TailHold (实时流追加至 ReplayStream)<br/>2. FreezeOverlay 截图定格 + 提高 TimeScale
        X->>X: RunTeardown (保留底层连接 + NetPump)
        X->>H: EpochAck(Epoch)
        Note over H: EpochAck 之前 X 的旧校验和一律丢弃<br/>之后按录像起始 ID 逐条比对
        X->>X: RunRebuilder.EnterRecordedCombat<br/>快进 ActionId / HookId / ChoiceId / ChecksumId
        Y->>H: 实时出牌消息
        H-->>X: 转发实时消息 (落入 TailHold 尾部流)
        X->>X: ReplayFeeder 高速回放历史 + 尾部流<br/>(若遇实时本地选择，提前撤定格弹出选择框)
    end

    X->>X: 流空且执行器空闲持续 2 帧 → 撤除 TailHold
    X->>H: CaughtUp(Epoch, NextChecksumId)
    Note over H: 宽限期：再连续匹配 3 个校验和<br/>且追平房主最新 NextId
    H->>H: 撤除 HostVerifier & RequestDeduplicator<br/>无缝交还原版 ChecksumTracker
```

**关键不变量**：
1. **选择不丢不重**：`ClientCatchUp` 追踪本机已发出的最大选择编号 `_nextOwnChoiceId`；录像复制后、收到 `EpochAck` 前抵达房主的 X 自身选择由 `EchoChoice` 回传补入流中，避免重放时让玩家重复选择或永久阻塞。
2. **活局请求精确去重**：`RequestDeduplicator` 按录像已记录的 `(Kind, Key)` 次数抵消 X 重放期间重复发出的就绪 / 钩子 / 恢复请求，同时放行追帧期间真实发生的实时回合结束信号。
3. **升级安全交接**：若追帧期间房主下发 `ReloadStart`，客机在包处理器内同步撤除 `TailHold`、开启原版消息缓冲并取消追帧（在 `RunManager.Launch()` 前检查取消令牌，绝不将新局缓冲消息冲入旧追赶局），同时将定格遮罩无缝移交回档流程，画面不闪断。

---

### 3.2 Tier C：全员不断线回档与纪元围栏

当单人追帧不可用、超时未收敛，或进房校准检测到客机本地状态已偏离时，触发全员不断线回档：

```mermaid
sequenceDiagram
    participant H as Host (房主)
    participant X as Client X
    participant Y as Client Y

    H->>H: 选定内存快照 (战斗录像起点 / HostSaveCache)<br/>CaptureAll() → BeforeReload()<br/>对 X、Y 立起 Fence 围栏
    H->>H: RunTeardown (保持连接)
    H->>X: ReloadStart(Epoch, Save, Players, Contributions)
    H->>Y: ReloadStart(Epoch, Save, Players, Contributions)

    par 客机 X 收到 ReloadStart
        X->>X: 同步对 Y 立起 Fence<br/>SetBufferMessages(true) 保护房主新局包<br/>RunTeardown
        X->>H: EpochAck(Epoch)
    and 客机 Y 收到 ReloadStart
        Y->>Y: 同步对 X 立起 Fence<br/>SetBufferMessages(true) 保护房主新局包<br/>RunTeardown
        Y->>H: EpochAck(Epoch)
    and 房主本地重建
        H->>H: RunRebuilder.Load (含 ConnectedPeers 掉线补报)
    end

    H->>H: 收到 X 的 EpochAck → 撤除 X 围栏
    H->>X: FenceLifted(Epoch, X)
    H->>Y: FenceLifted(Epoch, X)
    H->>H: 收到 Y 的 EpochAck → 撤除 Y 围栏
    H->>X: FenceLifted(Epoch, Y)
    H->>Y: FenceLifted(Epoch, Y)

    Note over H,Y: 所有端 Launch 后进入目标房间<br/>由原版/Tier A 进房同步屏障完成最终全员对齐
```

**为什么 `Fence` + `EpochAck` + 原版缓冲能严格隔离新旧时间线？**
* 底层传输使用 `Reliable` 有序通道：某客机在拆局完成并发送 `EpochAck` 后，其所有旧局遗留包必然已在 `EpochAck` 之前被房主接收并丢弃。
* 房主转发的广播包同样有序：房主在收到客机 X 的 `EpochAck` 后立刻发送 `FenceLifted(X)`，因此所有客机在收到 `FenceLifted(X)` 之后收到的来自 X 的转发包必然全部属于新纪元。
* 拆局窗口内若某客机意外断网，旧 `RunLobby` 已销毁而新 `RunLobby` 尚未建立；房主在 `SetUpSavedMultiplayer` 返回瞬间立刻比对 `NetHostGameService.ConnectedPeers`，对缺失玩家调用原版 `RunLobby.OnDisconnectedFromClientAsHost` 补报离场并自动向其余客机下发 `PlayerLeftMessage`，彻底消除幽灵玩家导致的进房同步死锁。

---

## 4. `InboundGate` 门禁管道设计

所有入站网络消息在反序列化及房主转发后、进入原版缓冲与处理器前，统一流经 `NetMessageBus.SendMessageToAllHandlers` 上的 `InboundGate`：

| 过滤器 | 生效端与阶段 | 核心职责 |
| --- | --- | --- |
| `Fence` | 房主与客机 · Tier C | 丢弃未撤围栏的对端旧纪元游戏性消息；`ResyncPacket` 始终豁免 |
| `HostVerifier` | 房主 · Tier B | 接管追帧客机的校验和消息，执行 `EpochAck` 前丢弃、录像起连续比对与 3 校验和宽限期 |
| `RequestDeduplicator` | 房主 · Tier B | 按录像计数精确丢弃客机重放产生的历史请求副本，放行实时新请求 |
| `TailHold` | 客机 · Tier B | 捕获追帧期间实时到达的游戏性消息追加至 `ReplayStream`；中止追帧后切换为纯丢弃模式直至重载接管 |

常态下 `InboundGate` 过滤器列表为空，补丁前缀仅作一次空集合判断即直接返回 `true`，几乎零运行时开销；需要重新投递消息时通过 `_redispatching` 标志安全重入原版分发。

---

## 5. 故障域隔离与版本韧性

1. **五域独立降级（`Features`）**：启动时任一反射成员或必要补丁失效，仅停用受影响的 `Feature`（`Core` / `RoomSync` / `Rebuild` / `CatchUp` / `Reload`）及其前置依赖项；房主在握手 `Welcome` 中只通告本机可用子集，保证主客机能力集合始终对称。
2. **拷贝漂移检测（`VanillaCopyGuard`）**：对 4 处行为复刻方法提取 IL 字节数组并计算 SHA-256，版本变动第一时间留痕告警。
3. **处理器泄漏清扫（`HandlerSweeper`）**：每次进局前（`RunManager.InitializeShared` 前缀）拍摄 `NetMessageBus._messageHandlers` 基线快照；无断线拆局后对比差集，自动清扫原版或第三方模组遗漏的局内消息处理器（仅豁免本模组通道），避免连续多次重建后出现重复触发或幽灵回调。
4. **单机零副作用**：非联机会话下不创建 `ResyncSession`，全部入站门禁与恢复逻辑均处于休眠状态。

<div align="center">

# 联机不同步修复（HostResync）

**《杀戮尖塔2》联机数据不同步综合解决方案**
*切房静默校准 · 战斗单人追帧自愈 · 全员不断线回档 · 零侵入模组状态接入*

[![Slay the Spire 2](https://img.shields.io/badge/Slay%20the%20Spire%202-0.114.0-2d6cdf?style=flat-square)](https://store.steampowered.com/)
[![.NET](https://img.shields.io/badge/.NET-9.0-512bd4?style=flat-square)](https://dotnet.microsoft.com/)
[![Single DLL](https://img.shields.io/badge/Distribution-Single%20DLL%20%C2%B7%20Zero%20Deps-1f883d?style=flat-square)](https://github.com/s1f102500012/HostResync/releases)
[![Wire Protocol](https://img.shields.io/badge/Wire%20Protocol-v1%20%C2%B7%20Single%20Envelope-0969da?style=flat-square)](docs/ARCHITECTURE.md)
[![Verify](https://img.shields.io/github/actions/workflow/status/s1f102500012/HostResync/verify.yml?style=flat-square&label=Checks)](https://github.com/s1f102500012/HostResync/actions/workflows/verify.yml)
[![License: MIT](https://img.shields.io/badge/License-MIT-yellow?style=flat-square)](LICENSE)

[**English**](README.en.md) · [**架构白皮书**](docs/ARCHITECTURE.md) · [**模组接入指南**](docs/INTEGRATION.md) · [**开发文档**](docs/DEVELOPMENT.md) · [**更新日志**](CHANGELOG.md)

</div>

---

## 为什么需要它？

在《杀戮尖塔2》原版联机机制中，各端独立模拟游戏逻辑并依赖校验和维持一致：

| 痛点场景 | 原版联机表现 | 接入 **HostResync** 后 |
| --- | --- | --- |
| **切房状态漂移** | 各端保留各自上报的玩家数据，商店、奖励、事件房的微小差异被带入下一场战斗 | **进房校准（Tier A）**：等待异步结算落地后统一对齐全队状态、随机数流与共享遗物池 |
| **战斗中数据不同步** | 校验和一有分歧立即中断同步，直接将客机踢回主菜单，对局被迫中断 | **单人追帧（Tier B）**：房主与队友**不暂停、不断线**；仅出错客机在定格画面后高速重放追平并连续校验自证 |
| **无法局部追平的分歧** | 必须全员退出大厅，房主重开读档房间，所有玩家重新加入 | **不断线回档（Tier C）**：保持现有网络连接，经纪元围栏隔离旧局消息，全员从内存快照原地重建 |
| **持续性必现分歧** | 反复踢人或重连死循环 | **熔断降级（Tier D）**：单场 / 单局触达上限自动退回原版，绝不卡死对局，也不改写磁盘存档 |
| **其他模组自定义状态** | 重建对局后静态字段或自有状态丢失 | **零依赖贡献者特性**：无需引用本 DLL，一行特性即可随追帧与回档自动同步自定义状态 |

> **基本规格**：模组 ID `HostResync`（作者：Natsuki）· 目标版本 `0.114.0` · 单 DLL 零前置依赖（仅 `HostResync.json` + `HostResync.dll`）· 联机需房间内全员安装相同版本。

---

## 三级渐进式自愈架构

本模组严格遵循**“最低干扰优先”**原则：能在进房前消解的偏差绝不留到战斗内，能单人追帧修复的分歧绝不打断全队，仅在必要时升级为全员不断线回档。

```mermaid
flowchart TD
    A["进入新房间 / 常规战斗运行"] --> B["Tier A · 进房状态校准<br/>等待异步结算落地 → 下发权威快照与 SyncRound"]
    B --> C{"客机自身指纹一致？"}
    C -- "一致" --> D["静默放行，零界面感知"]
    C -- "存在偏差" --> E["DivergenceRouter · 不同步汇流决策"]

    D --> F{"战斗中校验和一致？"}
    F -- "一致" --> D
    F -- "检测到分歧" --> E

    E --> G{"战斗录像可用<br/>且 5s 内达到安全时机<br/>且未超单场追帧上限？"}
    G -- "是" --> H["Tier B · 单客机追帧恢复<br/>定格画面 + TailHold 暂存实时流<br/>无断线拆局 → 高速重放 → 连续 3 校验和自证"]
    H --> I{"15s 内追平且自证通过？"}
    I -- "是" --> J["无缝回归实时战斗<br/>房主与队友全程零中断"]
    I -- "否" --> K{"未超单局回档上限？"}
    G -- "否" --> K

    K -- "是" --> L["Tier C · 全员不断线回档<br/>Fence 隔离旧局消息 → 原地无断线重建<br/>进房同步屏障重新对齐"]
    L --> D
    K -- "否" --> M["Tier D · 熔断安全退回<br/>停用本局自动修复，交还原版处理<br/>磁盘存档保持完好"]
```

完整协议帧格式、双端时序图与原版状态机隔离证明请阅读 [**架构与协议白皮书 (`docs/ARCHITECTURE.md`)**](docs/ARCHITECTURE.md)。

---

## 核心工程特性

* **单信封多路复用线协议（Single-Envelope Wire Protocol）**
  原版将所有 `INetMessage` 按类型名排序压入单字节全局编号表。本模组仅注册 **1 个** `ResyncPacket` 信封（`ProtocolVersion = 1`），内部通过 `PacketKind` 多路复用 13 种强类型控制载荷，并设 `ShouldBuffer = false` 确保控制流穿透原版消息缓冲。
* **总线级无侵入入站门禁（`InboundGate` Pipeline）**
  单一入口挂接在 `NetMessageBus.SendMessageToAllHandlers`，位于房主转发之后、原版缓冲与处理器之前。常态零开销直通；恢复期间按需插拔 `Fence`（纪元围栏）、`HostVerifier`（校验自证）、`RequestDeduplicator`（重放请求计数去重）与 `TailHold`（实时尾部捕获），生命周期天然跨越拆局与重建。
* **IL 字节码漂移哨兵（`VanillaCopyGuard`）**
  启动期对 4 处复刻原版流程的方法（含 `async` 状态机 `MoveNext`）计算 IL 字节流 SHA-256 指纹；一旦游戏版本更新改变了原版同步或拆局步骤，立即在启动日志输出 `[VanillaCopyGuard] DRIFT` 预警，杜绝静默失效。
* **细粒度功能降级与第三方模组冲突审计（`PatchCatalog`）**
  18 个补丁类（30 个目标方法）全部分级归属至 `Core` / `RoomSync` / `Rebuild` / `CatchUp` / `Reload` 五个独立功能域，且全部可跳过型前缀统一设为 `Priority.Low`。启动期自动校验私有字段与补丁冲突，若有第三方模组前缀排在本模组跳过型前缀之后，自动点名告警；单域失效绝不拖垮全局。
* **实时选择提前出口与掉线防死锁**
  追帧期间若轮到玩家做出实时选牌 / 选遗物，自动提前撤去定格画面与倍速并弹出选择界面，剩余流事件在后台静默补完；回档重建期间若有客机掉线，新大厅建立瞬间对照底层 `ConnectedPeers` 补走原版离场路径，彻底杜绝进房同步永久死锁。

---

## 安装

从 [Releases](https://github.com/s1f102500012/HostResync/releases) 下载发行包，解压后将 `HostResync` 文件夹放入游戏的 `mods` 目录：

| 平台 | 路径 |
| --- | --- |
| Windows | `<游戏目录>/mods/HostResync/` |
| macOS | `SlayTheSpire2.app/Contents/MacOS/mods/HostResync/` |

目录内应包含 `HostResync.json` 和 `HostResync.dll`。如需从源码自行构建，请见 [开发文档](docs/DEVELOPMENT.md)。

---

## 局内运行表现

正常游玩期间没有任何常驻按钮或干扰界面，仅在检测到数据偏差并触发恢复时按级别介入：

| 恢复级别 | 触发时机 | 出问题的玩家看到什么 | 其他玩家看到什么 |
| --- | --- | --- | --- |
| **进房校准** | 每次进入新房间 | 无提示；若本机自身状态与房间基准不一致，进房完成后自动转入追帧或回档 | 无提示 |
| **单人追帧** | 常规战斗中校验不一致 | 画面短暂定格，右下角显示「正在修复不同步」，追平后自动淡出恢复；若遇到需要本人实时做出的选牌或选遗物，提前解除定格弹出选择界面 | 该玩家短暂停顿，其余人照常出牌 |
| **不断线回档** | 无法单人追帧、追帧失败，或非战斗房间发现分歧 | 画面定格并居中提示正在恢复对局，完成后回到当前房间入口并显示顶部提示 | 同左 |

界面提示文案在简体、繁体中文下显示中文，其余语言自动切换为英文。

---

## 联机规则与兼容性

### 联机规则
* **版本一致握手**：房间内所有玩家均安装同一版本的本模组且协议版本匹配时才会启用自动修复；若有人未安装或版本不一致，本局自动退回原版联机行为，不影响正常开局。
* **房主配置权威**：各档开关、追帧倍速与熔断上限统一以房主配置为准，在会话握手阶段通过 `Welcome` 下发给所有客机。
* **掉线与静默超时兜底**：不断线回档期间掉线的客机由新大厅自动补报离场；15 秒未回复确认的静默客机将被主动断开并解除围栏，之后仍可按原版方式重新加入存档。

### 兼容性与边界
* 默认兼容所有仅使用原版 `Player`、`CardModel`、`RelicModel`、`PowerModel`、`PotionModel` 与 `SerializableRun` 字段的内容模组。
* 将影响联机结算的状态存放在静态字段或自有文件中的模组，可通过无依赖贡献者特性接入，详见 [接入文档](docs/INTEGRATION.md)。
* 若某台客机因模组版本不同、本地配置差异或非确定性逻辑导致**同一操作每次都算出不同结果**，达到熔断上限（默认单场战斗每名客机最多追帧 2 次、单局最多回档 5 次）后自动停用本局修复并交还原版处理。
* 由事件直接进入的战斗没有独立地图点战斗录像起点，此类战斗出现不同步时直接走全员不断线回档。
* 追帧与回档在底层复用原版读档路径，每次重建会使对局统计中的「读档次数」加 1；磁盘上的存档文件全程不会被本模组改写。

---

## 设置文件

开箱即用，无需配置。如需定制各级别开关、提示或熔断阈值，可在 `mods/HostResync/` 下（与 `HostResync.dll` 同级）放置 `host_resync.jsonc`（模板见 [`examples/host_resync.jsonc`](examples/host_resync.jsonc)）：

```jsonc
{
  // 进房状态校准（Tier A）
  "RoomSync": true,
  // 战斗内单人追帧恢复（Tier B）
  "CatchUp": true,
  // 全员不断线回档（Tier C）
  "Reload": true,
  // 是否在画面顶部显示恢复完成或降级提示
  "Notices": true,
  // 单人追帧时的游戏倍速（范围 1～16）
  "CatchUpTimeScale": 8,
  // 同一场战斗内单名客机最多追帧次数，超出后升级为不断线回档
  "CatchUpsPerCombat": 2,
  // 单局最多不断线回档次数，超出后本局停用自动修复
  "ReloadsPerRun": 5
}
```

扩展名必须使用 `.jsonc`（游戏会将模组目录中的 `.json` 文件当作模组清单解析）。联机时仅房主的设置生效，缺省字段保留默认值，越界数值自动按合法边界裁剪。

---

## 给模组作者

如果你的模组将影响联机结算的对局状态保存在静态字段或自有结构中，只需在自己的程序集内声明同名特性 `HostResyncContributorAttribute` 并标注在静态类上，**无需引用 `HostResync.dll`**：

```csharp
[AttributeUsage(AttributeTargets.Class)]
internal sealed class HostResyncContributorAttribute : Attribute { }

[HostResyncContributor]
internal static class MyModResync
{
    public const string Key = "mymod.run_state";
    public const int Version = 1;
    public static byte[]? CaptureRun() { ... }
    public static void ApplyRun(byte[] data) { ... }
}
```

完整成员契约、调用时序与可直接复制的样板代码见 [接入文档](docs/INTEGRATION.md) 及 [`examples/HostResyncContributorExample.cs`](examples/HostResyncContributorExample.cs)。

---

## 文档索引

| 文档 | 受众与内容 |
| --- | --- |
| [**架构与协议白皮书**](docs/ARCHITECTURE.md) | 架构师 / 审阅者：模块分层、单人追帧与回档围栏时序图、13 种载荷线协议规范与安全证明 |
| [**开发与维护文档**](docs/DEVELOPMENT.md) | 开发者：环境搭建、命令行与脚本构建、18 类补丁清单、私有成员表与游戏版本适配清单 |
| [**模组接入指南（中 / 英）**](docs/INTEGRATION.md) | 其他模组作者：零依赖 `HostResyncContributorAttribute` 规范、生命周期回调与排错日志 |
| [**更新日志**](CHANGELOG.md) | 玩家与维护者：各版本变更记录 |

---

## 常见问题

<details>
<summary><b>安装了模组，为什么发生不同步时仍然被踢回主菜单？</b></summary>

1. 确认房间内**所有玩家**均安装了本模组，且版本号完全一致。
2. 查看游戏日志中以 `[HostResync]` 开头的行，确认是否因两端模组版本/配置不同引发必现分歧，触发了单局恢复上限而自动降级。
</details>

<details>
<summary><b>为什么有时只卡一两秒就恢复了，有时却回到当前房间入口？</b></summary>

常规地图战斗默认优先走单人追帧（Tier B），仅让出错客机后台重放追平；如果该战斗是由事件直接触发（无独立录像起点）、追帧超时，或者同一场战斗分歧超过单场追帧上限，会自动升级为全员不断线回档（Tier C），从当前房间入口重新对齐。
</details>

<details>
<summary><b>如何定位日志与提交问题反馈？</b></summary>

游戏日志中所有以 `[HostResync]` 开头的记录均来自本模组，包含握手结果、差异字段明细（如金币 / 血量 / 牌组 / 遗物）以及每次恢复的触发原因。提交反馈请使用仓库的 [不同步报告模板](https://github.com/s1f102500012/HostResync/issues/new/choose)。
</details>

---

## 许可

代码与文档以 [MIT](LICENSE) 许可开源。仓库不包含任何游戏素材：运行期提示文字使用游戏自带字体渲染，相关资源版权归 Mega Crit 所有。

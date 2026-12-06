# 接入文档（给模组作者）

[English](INTEGRATION.en.md) · [README](../README.md)

联机不同步修复在切换房间时校准玩家、随机数与遗物池状态，并在发生数据不同步时通过重建战斗（单人追帧）或重新载入房间存档（全员不断线回档）恢复对局。其他模组可按状态存储位置判断是否需要接入：

| 状态存放位置 | 是否需要接入 |
| --- | --- |
| 原版 `Player`、`CardModel`、`RelicModel`、`PowerModel`、`PotionModel` 或 `SerializableRun` 已有字段 | 无需任何配置 |
| 模组自身的静态字段、单例字典或独立缓存文件，且数值会影响后续联机结算 | 声明 `HostResyncContributorAttribute` 接入 |

接入完全基于特性名反射发现，没有加载顺序限制，也**无需引用 `HostResync.dll`**。

## 默认兼容

以下常见模组形态无需编写任何适配代码即可随恢复流程正常工作：

- **常规卡牌、遗物、药水、能力与敌人模组**：进房校准直接传输 `SerializablePlayer`，追帧与回档直接从房主的 `SerializableRun` 重建并重放动作流，模型实例会按房主状态完整重建。
- **使用原版扩展存档字段的模组**：只要数据随 `RunState` / `SerializableRun` 一起序列化与反序列化，重建时自然包含在内。
- **纯客户端表现或界面模组**：不影响联机校验和与游戏逻辑的本地状态无需同步。

只有当模组把**会影响联机游戏逻辑或校验和的对局期数据**存放在 `SerializableRun` 之外（例如 `static Dictionary<...>` 计数器、跨房间自定义池）时，追帧或回档重建才需要由房主采集这份数据并发给重建方写入。

## 贡献者特性接入

在你自己的模组程序集中声明一个名为 `HostResyncContributorAttribute` 的特性（命名空间任意，`internal` 即可），并标注在包含静态成员的 `static` 类上：

```csharp
using System;

[AttributeUsage(AttributeTargets.Class)]
internal sealed class HostResyncContributorAttribute : Attribute
{
}

[HostResyncContributor]
internal static class MyModResync
{
	public const string Key = "mymod.run_state";
	public const int Version = 1;

	public static byte[]? CaptureRun()
	{
		// 在房主端调用：返回当前对局的额外状态字节，返回 null 表示当前无需同步
		return ...;
	}

	public static void ApplyRun(byte[] data)
	{
		// 在每台执行重建的机器上调用：将房主采集的字节恢复到本机状态
	}

	public static void BeforeReload()
	{
		// 可选：全员不断线回档拆掉旧局前调用
	}

	public static void AfterReload()
	{
		// 可选：全员不断线回档进入新房间后调用
	}
}
```

### 成员契约

目标类必须是 `static class`（即 IL 层面的 `abstract sealed`），成员可为 `public` 或 `non-public` 静态成员：

| 成员 | 必填 | 签名要求 | 说明 |
| --- | --- | --- | --- |
| `Key` | 是 | `string` 常量、静态字段或静态属性 | 全局唯一标识，建议使用 `<ModId>.<模块名>` |
| `Version` | 是 | `int` 常量、静态字段或静态属性 | 序列化字节格式版本号；格式变更时递增 |
| `CaptureRun` | 是 | `static byte[]? CaptureRun()` | 房主在发起单人追帧或全员回档前调用；返回 `null` 时跳过发送该项 |
| `ApplyRun` | 是 | `static void ApplyRun(byte[] data)` | 重建方在 `RunState.FromSerializable` **之前**调用，用房主发来的字节覆盖本机状态 |
| `BeforeReload` | 否 | `static void BeforeReload()` | 全员不断线回档拆掉旧局之前在每台机器上调用，可用于清理旧局订阅或缓存 |
| `AfterReload` | 否 | `static void AfterReload()` | 全员不断线回档载入房间完成后在每台机器上调用 |

## 调用顺序与规则

- **发现时机**：首次触发追帧或回档时扫描当前 `AppDomain` 中所有非动态程序集，按特性类型短名称 `HostResyncContributorAttribute` 绑定委托并缓存。
- **反序列化前写入**：`ApplyRun` 严格在 `RunState.FromSerializable(save)` 之前执行。如果你的模组在模型反序列化钩子中读取自己的静态状态，此时读到的已经是房主同步过来的最新值。
- **单人追帧与全员回档的区别**：
  - 单人追帧时：房主调用 `CaptureRun`，仅出问题正在重建的那台客机调用 `ApplyRun`；不会触发 `BeforeReload` 与 `AfterReload`。
  - 全员不断线回档时：房主先调用 `CaptureRun`，随后房主与所有客机在拆局前调用 `BeforeReload`、重建前调用 `ApplyRun`、进入房间后调用 `AfterReload`（房主自身也会走一遍 `ApplyRun`，保证各端路径完全对称）。
- **版本与缺失保护**：若某台客机缺少对应 `Key` 的贡献者，或客机上的 `Version` 与房主不一致，模组会记录警告并跳过该项，不会抛出异常中断恢复。
- **异常隔离**：所有贡献者回调均包裹在异常边界内；单个回调抛错只会写入错误日志，不影响本模组及其他贡献者继续执行。

完整可直接复制的样板文件见 [`examples/HostResyncContributorExample.cs`](../examples/HostResyncContributorExample.cs)。

## 调试

游戏日志中以 `[HostResync]` 开头的接入相关记录：

- `Contributor <Key> v<Version> from <Assembly>.`：已发现并成功绑定该贡献者类。
- `<Type> is marked as a contributor but lacks Key, Version, byte[]? CaptureRun() or ApplyRun(byte[]); ignored.`：贡献者类缺少必填成员或签名不匹配，已被忽略。
- `No local contributor for <Key>; its state stays as it is on this machine.`：本机未安装提供该 `Key` 的模组或版本不同。
- `Contributor <Key> is version <Local> here but <Host> on the host; skipped.`：房主与客机的贡献者数据版本不一致，已跳过写入。
- `<Key>.CaptureRun failed: ...` / `<Key>.ApplyRun failed: ...`：贡献者回调内部抛出异常。

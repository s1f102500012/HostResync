<div align="center">

# Multiplayer Desync Recovery (HostResync)

**A Progressive Multiplayer Desync Prevention & Self-Healing Solution for Slay the Spire 2**
*Room-Entry Calibration · Single-Client Combat Catch-Up · Seamless In-Session Reload · Zero-Dependency Mod State Sync*

[![Slay the Spire 2](https://img.shields.io/badge/Slay%20the%20Spire%202-0.114.0-2d6cdf?style=flat-square)](https://store.steampowered.com/)
[![.NET](https://img.shields.io/badge/.NET-9.0-512bd4?style=flat-square)](https://dotnet.microsoft.com/)
[![Single DLL](https://img.shields.io/badge/Distribution-Single%20DLL%20%C2%B7%20Zero%20Deps-1f883d?style=flat-square)](https://github.com/s1f102500012/HostResync/releases)
[![Wire Protocol](https://img.shields.io/badge/Wire%20Protocol-v1%20%C2%B7%20Single%20Envelope-0969da?style=flat-square)](docs/ARCHITECTURE.md)
[![Verify](https://img.shields.io/github/actions/workflow/status/s1f102500012/HostResync/verify.yml?style=flat-square&label=Checks)](https://github.com/s1f102500012/HostResync/actions/workflows/verify.yml)
[![License: MIT](https://img.shields.io/badge/License-MIT-yellow?style=flat-square)](LICENSE)

[**中文**](README.md) · [**Architecture Whitepaper**](docs/ARCHITECTURE.md) · [**Integration Guide**](docs/INTEGRATION.en.md) · [**Development Notes**](docs/DEVELOPMENT.md) · [**Changelog**](CHANGELOG.md)

</div>

---

## Why HostResync?

In Slay the Spire 2's base multiplayer architecture, every peer simulates gameplay locally and validates consistency via checksums:

| Failure Mode | Base-Game Behavior | With **HostResync** |
| --- | --- | --- |
| **Out-of-combat drift** | Each peer keeps its own room-entry player state; minor shop, reward or event differences leak into the next combat | **Room Calibration (Tier A)**: waits for pending async effects to settle, then aligns party state, RNG streams and shared relic pool before entry |
| **Mid-combat checksum mismatch** | Immediately aborts synchronization and kicks the diverged client back to the main menu | **Single-Client Catch-Up (Tier B)**: host and teammates **never pause or disconnect**; only the affected client replays locally behind a frozen frame and proves convergence |
| **Unrecoverable combat or room drift** | Everyone must leave the run, host reloads a new lobby, and all clients reconnect manually | **In-Session Reload (Tier C)**: keeps the live connection open, fences off stale-timeline packets, and reloads every peer from an in-memory snapshot |
| **Deterministic mod/config mismatch** | Endless kicks or reload loops | **Circuit Breaker (Tier D)**: automatically yields back to base-game handling once retry limits are reached; disk saves stay untouched |
| **External mod static state** | Lost when a run is rebuilt | **Zero-Dependency Contributor API**: one attribute with no DLL reference keeps custom run state synchronized across catch-ups and reloads |

> **Specs**: Mod ID `HostResync` (author: Natsuki) · Target version `0.114.0` · Single DLL, zero dependencies (`HostResync.json` + `HostResync.dll`) · Every player in a multiplayer lobby must run the same version.

---

## Progressive Self-Healing Pipeline

HostResync always selects the **lowest-disruption recovery tier** available—preventing drift before combat begins, isolating single-client combat repairs from the rest of the party, and escalating to a full-party in-session reload only when necessary.

```mermaid
flowchart TD
    A["Room Transition / Live Combat"] --> B["Tier A · Room-Entry Calibration<br/>Await pending effects → Broadcast authoritative snapshot & SyncRound"]
    B --> C{"Client self-fingerprint matches?"}
    C -- "Yes" --> D["Zero-UI silent pass-through"]
    C -- "Drift detected" --> E["DivergenceRouter · Recovery Arbiter"]

    D --> F{"Combat checksums match?"}
    F -- "Yes" --> D
    F -- "Mismatch" --> E

    E --> G{"Usable combat replay<br/>& safe moment within 5s<br/>& under per-combat cap?"}
    G -- "Yes" --> H["Tier B · Single-Client Catch-Up<br/>Freeze frame + TailHold live stream<br/>Hot teardown → Fast-forward replay → 3 consecutive checksum proofs"]
    H --> I{"Converged within 15s?"}
    I -- "Yes" --> J["Seamless return to live combat<br/>Zero interruption for teammates"]
    I -- "No" --> K{"Under per-run reload cap?"}
    G -- "No" --> K

    K -- "Yes" --> L["Tier C · In-Session Reload<br/>Fence stale-epoch traffic → Local rebuild on live connection<br/>Room-sync barrier realigns all peers"]
    L --> D
    K -- "No" --> M["Tier D · Circuit Breaker Fallback<br/>Disable automatic recovery for this run<br/>Disk save remains intact"]
```

For wire-level frame layouts, sequence diagrams and causal-barrier proofs, see the [**Architecture Whitepaper (`docs/ARCHITECTURE.md`)**](docs/ARCHITECTURE.md) (in Chinese).

---

## Engineering Highlights

* **Single-Envelope Wire Protocol**
  Because the base game sorts every `INetMessage` type name into a single byte-indexed table, HostResync registers only **one** `ResyncPacket` envelope (`ProtocolVersion = 1`) and multiplexes 13 strongly typed payloads via `PacketKind` with `ShouldBuffer = false` so control traffic flows unimpeded while gameplay packets are buffered.
* **Bus-Level `InboundGate` Filter Pipeline**
  A single entry point on `NetMessageBus.SendMessageToAllHandlers` (post-relay, pre-buffer) incurs near-zero overhead during live play and dynamically composes `Fence`, `HostVerifier`, `RequestDeduplicator` and `TailHold` across run teardowns and rebuilds.
* **IL Drift Sentinel (`VanillaCopyGuard`)**
  At startup, SHA-256 hashes are computed over the IL bytecode (including async state-machine `MoveNext` bodies) of all 4 reproduced vanilla workflows, emitting `[VanillaCopyGuard] DRIFT` warnings immediately if a game patch alters underlying vanilla semantics.
* **Granular Feature Degradation & Mod Conflict Auditing (`PatchCatalog`)**
  All 18 patch classes (30 targets) belong to 5 independently degradable feature tiers (`Core`, `RoomSync`, `Rebuild`, `CatchUp`, `Reload`). Every skipping prefix runs at `Priority.Low`, and startup auditing explicitly logs any third-party mod prefix ordered behind a skipping patch.
* **Live-Choice Early Exit & Disconnect Deadlock Protection**
  If a catching-up client reaches a live local card or relic choice before the tail stream empties, the frozen frame and time-scale lift early while remaining events finish draining in the background. Peers that disconnect during the teardown-to-rebuild window are reconciled against `ConnectedPeers` immediately after the new `RunLobby` is constructed so room sync never deadlocks.

---

## Installation

Download the release archive from [Releases](https://github.com/s1f102500012/HostResync/releases) and extract the `HostResync` folder into the game's `mods` directory:

| Platform | Path |
| --- | --- |
| Windows | `<game folder>/mods/HostResync/` |
| macOS | `SlayTheSpire2.app/Contents/MacOS/mods/HostResync/` |

The folder should contain `HostResync.json` and `HostResync.dll`. To build from source, see the [development notes](docs/DEVELOPMENT.md).

---

## In-Game Behavior

There is no persistent HUD clutter and nothing to configure during normal play. Recovery appears only when state divergence is detected:

| Recovery Tier | Trigger | What the Affected Player Sees | What Teammates See |
| --- | --- | --- | --- |
| **Room Calibration** | Every room entry | Nothing; if the client's own local player state disagrees with the host snapshot, catch-up or reload follows automatically | Nothing |
| **Single-Client Catch-Up** | Checksum mismatch in a regular combat | Screen briefly freezes with "Recovering desync" in the bottom-right corner, then fades seamlessly into live combat (lifting early if a live choice requires input) | Brief pause from that player while everyone else keeps playing |
| **In-Session Reload** | Catch-up unavailable/unsuccessful, or out-of-combat drift | Frozen frame with centered recovery notice, then restarts cleanly from the current room entrance | Same |

UI strings display in Chinese under Simplified/Traditional Chinese and in English under all other locales.

---

## Multiplayer & Compatibility

### Multiplayer Rules
* Automatic recovery activates only when every player in the lobby runs the exact same version of `HostResync`. Mixed or unmodded lobbies fall back cleanly to base-game behavior.
* The host's settings apply to the entire lobby and are propagated in the `Welcome` handshake packet.
* Silent peers that fail to acknowledge a reload within 15 seconds are disconnected and unfenced so the remaining party completes room sync and the departed player can rejoin later.

### Compatibility & Limits
* Works out of the box with content mods whose state lives inside standard `Player`, `CardModel`, `RelicModel`, `PowerModel`, `PotionModel` and `SerializableRun` fields.
* Mods storing gameplay-affecting run state in static fields or external files can opt in via the contributor attribute; see the [integration guide](docs/INTEGRATION.en.md).
* Deterministic divergences caused by mismatched mod versions or local gameplay configs hit the retry limits (default: 2 catch-ups per player per combat, 5 reloads per run) and disable automatic recovery for the rest of the run.
* Event-initiated combats have no standalone map-point combat recording and escalate directly to an in-session reload.
* Rebuilding via the base game's load path increments the run's reload counter by 1; disk save files are never altered.

---

## Settings File

Works out of the box with sensible defaults. To customize recovery tiers or breaker thresholds, create `host_resync.jsonc` in `mods/HostResync/` next to `HostResync.dll` (template at [`examples/host_resync.jsonc`](examples/host_resync.jsonc)):

```jsonc
{
  // Room-entry state calibration (Tier A)
  "RoomSync": true,
  // Single-client combat catch-up (Tier B)
  "CatchUp": true,
  // Full-party in-session reload (Tier C)
  "Reload": true,
  // Show top-of-screen notices after reloads or fallback
  "Notices": true,
  // Game speed multiplier while catching up (clamped to 1..16)
  "CatchUpTimeScale": 8,
  // Max catch-ups per player per combat before escalating to reload
  "CatchUpsPerCombat": 2,
  // Max in-session reloads per run before disabling automatic recovery
  "ReloadsPerRun": 5
}
```

The extension must be `.jsonc` because the game treats `.json` files inside mod folders as mod manifests. Only the host's file applies in multiplayer.

---

## For Mod Authors

If your mod maintains gameplay-affecting run state outside `SerializableRun`, declare an internal `HostResyncContributorAttribute` in your own assembly and mark a static class—**no reference to `HostResync.dll` is required**:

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

See the [integration guide](docs/INTEGRATION.en.md) and [`examples/HostResyncContributorExample.cs`](examples/HostResyncContributorExample.cs) for the full contract, lifecycle order and debugging logs.

---

## Documentation Index

| Document | Audience & Scope |
| --- | --- |
| [**Architecture Whitepaper**](docs/ARCHITECTURE.md) | Architecture & protocol specification, Mermaid sequence diagrams, wire frame tables & safety invariants (Chinese) |
| [**Development Notes**](docs/DEVELOPMENT.md) | Building from source, 18-patch catalog, reflected vanilla surface & game-update porting guide (Chinese) |
| [**Integration Guide (EN / ZH)**](docs/INTEGRATION.en.md) | Soft-dependency `HostResyncContributorAttribute` contract and copy-ready template |
| [**Changelog**](CHANGELOG.md) | Release history (Chinese) |

---

## License

Code and documentation are released under the [MIT License](LICENSE). The repository contains no game assets: UI notices render with the game's built-in fonts at runtime, which belong to Mega Crit.

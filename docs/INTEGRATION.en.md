# Integration guide (for mod authors)

[中文](INTEGRATION.md) · [README](../README.en.md)

HostResync calibrates player state, RNG streams and the shared relic pool on room entry, and recovers from desyncs by rebuilding the combat on the diverged client (catch-up) or reloading the room save across the lobby (in-session reload). Whether your mod needs integration depends on where its run state lives:

| Where run state is stored | Integration needed |
| --- | --- |
| Base-game `Player`, `CardModel`, `RelicModel`, `PowerModel`, `PotionModel` or `SerializableRun` fields | None |
| Your own static fields, singleton dictionaries or custom files whose values affect multiplayer gameplay | Mark a static class with `HostResyncContributorAttribute` |

Discovery uses the attribute's simple type name via reflection: there are no load-order constraints and **no reference to `HostResync.dll` is needed**.

## Default support

Most mods work across room calibration, catch-up and reload without any extra code:

- **Standard card, relic, potion, power and enemy mods**: room calibration transfers `SerializablePlayer`, while catch-up and reload rebuild directly from the host's `SerializableRun` and replay the combat event stream.
- **Mods using base-game save extensions**: any data serialized into and restored from `SerializableRun` travels automatically.
- **Client-only UI or visual mods**: purely cosmetic state that never affects checksums or gameplay actions does not need synchronization.

Integration is only needed when your mod keeps **gameplay-affecting run state outside `SerializableRun`** (such as a `static` counter or custom pool that persists across rooms).

## Contributor attribute

Declare an attribute named `HostResyncContributorAttribute` inside your own assembly (any namespace and `internal` visibility work) and apply it to a `static` class:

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
		// Called on the host: return serialized run state, or null when nothing needs syncing
		return ...;
	}

	public static void ApplyRun(byte[] data)
	{
		// Called on each rebuilding machine: restore local state from the host's bytes
	}

	public static void BeforeReload()
	{
		// Optional: called before an in-session reload tears the old run down
	}

	public static void AfterReload()
	{
		// Optional: called after an in-session reload finishes entering the room
	}
}
```

### Member contract

The target type must be a `static class` (`abstract` and `sealed` in IL). Members can be `public` or `non-public` static members:

| Member | Required | Signature | Description |
| --- | --- | --- | --- |
| `Key` | Yes | `string` constant, static field or static property | Unique identifier, e.g. `<ModId>.<module>` |
| `Version` | Yes | `int` constant, static field or static property | Wire format version; increment whenever the byte layout changes |
| `CaptureRun` | Yes | `static byte[]? CaptureRun()` | Called on the host before sending a catch-up or reload; return `null` to skip sending |
| `ApplyRun` | Yes | `static void ApplyRun(byte[] data)` | Called on each rebuilding peer **before** `RunState.FromSerializable` |
| `BeforeReload` | No | `static void BeforeReload()` | Called on every peer before an in-session reload tears down the current run |
| `AfterReload` | No | `static void AfterReload()` | Called on every peer after an in-session reload finishes loading the room |

## Execution order and rules

- **Discovery**: All non-dynamic assemblies in `AppDomain.CurrentDomain` are scanned lazily the first time a catch-up or reload runs, matching `HostResyncContributorAttribute` by short type name.
- **Applied before deserialization**: `ApplyRun` runs right before `RunState.FromSerializable(save)`. If your mod's deserialization hooks read your static fields, they will already see the host's values.
- **Catch-up vs. reload**:
  - During a single-client catch-up, the host calls `CaptureRun` and only the rebuilding client calls `ApplyRun`. `BeforeReload` and `AfterReload` are not called.
  - During a full-party in-session reload, the host calls `CaptureRun`, and then every peer (host included) runs `BeforeReload` → teardown → `ApplyRun` → rebuild → `AfterReload`.
- **Version and missing-peer safety**: If a peer has no contributor with that `Key` or reports a different `Version`, a warning is logged and that entry is skipped cleanly.
- **Exception isolation**: Every callback runs inside an exception boundary; a faulted contributor logs an error without breaking recovery or other contributors.

A complete copy-ready template is available at [`examples/HostResyncContributorExample.cs`](../examples/HostResyncContributorExample.cs).

## Debugging

Lines starting with `[HostResync]` in the game log:

- `Contributor <Key> v<Version> from <Assembly>.`: contributor discovered and bound.
- `<Type> is marked as a contributor but lacks Key, Version, byte[]? CaptureRun() or ApplyRun(byte[]); ignored.`: missing required member or mismatched signature.
- `No local contributor for <Key>; its state stays as it is on this machine.`: no matching contributor registered on this client.
- `Contributor <Key> is version <Local> here but <Host> on the host; skipped.`: contributor `Version` mismatch between host and client.
- `<Key>.CaptureRun failed: ...` / `<Key>.ApplyRun failed: ...`: an unhandled exception was thrown inside the contributor callback.

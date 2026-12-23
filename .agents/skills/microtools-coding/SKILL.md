---
name: microtools-coding
description: Microtools coding rules — logging discipline, project layout, and build conventions. Load before writing or modifying code under Source/.
---

# Microtools Coding

## Logging

Only through `Microtools.Log`; never `Verse.Log` / `UnityEngine.Debug` from
product code.

```csharp
// Milestones, lifecycle changes, feature enable/disable:
Log.Info("feature.enabled", ("feature", "DirectHaul"));

// Hot paths, internal loop state (input handling, throttler decisions):
Log.Debug("throttle.decided", ("key", "input.R"), ("allowed", true));

// Recoverable anomalies, degraded operation:
Log.Warning("spawn.failed", ("def", def.defName));

// Invariant violations, unhandled exceptions:
Log.Error("state.corrupt", ("component", nameof(MicrotoolsMapComponent)));
```

- event: dot-notated token (`subject.outcome`), present tense, no prose
- vars: key/value pairs, every call names its values; `VARIABLES: {}` when
  none
- `Debug` for hot paths by design — do not gate calls yourself, the seam is
  cheap and grep-filterable

The wire format the seam emits (and testing greps for) is defined in
[AGENTS.md](../../AGENTS.md).

## Layout

```
Source/Microtools/            product assembly (net10.0)
  Features/<Name>/            one folder per feature (DirectHaul, StorageLens…)
  Settings/                   Mod settings + draw
  UI/                         widgets and components
Source/Microtools.Test/       Pickle steps assembly (see microtools-testing)
Mods/Microtools/              shipped mod; output: Mods/Microtools/1.7/Assemblies
Mods/Microtools.Test/         dev-only test mod; never publish to the Workshop
```

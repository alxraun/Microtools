---
name: microtools-testing
description: Microtools testing — running the Pickle suite through rwh, writing scenarios and steps, reading evidence from run logs, and diagnosing failures. Load when verifying behavior, changing test coverage, or investigating test and runtime failures.
---

# Microtools Testing

Run the suite only when the change is significant enough to verify (code or
behavior under test changed) — not after every edit.

```
python3 Scripts/test.py                        # full suite, smoke by default
python3 Scripts/test.py microtools-smoke.feature   # one feature (FILE NAME, never path)
python3 Scripts/test.py --seed 123             # reproduce a seeded failure
python3 Scripts/test.py --headed               # visible window
```

Exit contract: `0` pass, `1` fail/game error, `2` harness did not run.

Game/mod control beyond the gate uses [rwh](../rwh) —
load that skill for `rwh run/exec/status`, C# scripting, input, and screenshots.

## Layout

```
Source/Microtools.Test/
  Microtools.Test.Pickle.csproj   steps project (RimWorks.Pickle.Ref 7.*,
                                  ExcludeAssets="runtime"; ProductReference Private=false)
  Features/*.feature              Gherkin scenarios (deployed by the csproj)
  Steps/*.cs                      [PickleSteps] classes when built-in steps are not enough
Mods/Microtools.Test/
  About/About.xml                 packageId alx.microtools.test (dev-only)
  Pickle/Assemblies/              steps dll output
  Pickle/Features/                deployed features
```

The product assembly never references Pickle; steps bind to `Microtools.dll`
by name at run time. The Pickle mod supplies its own assemblies at run time.

## Pickle

Before writing scenarios, read the upstream docs cloned at
`.work/references/pickle/Docs/` (steps.md lists every built-in step).

- Built-in steps need no save for def/mod checks (main menu, ~seconds);
  scenario environments are built in code with world-setup steps
  (`a colonist ... exists`, `... is spawned at the stockpile`, ...) —
  no `.rws` fixtures are committed; determinism comes from the run seed.
- Selection is by feature FILE name; an empty filter match is exit 2.
- Tags: `@wip`, `@timeout:N`, `@seed:N`, `@retry:N`, `@same-world`,
  `@allow-errors`, `@film`, `@watch`.

## Evidence

- Primary source: `.rwh/runs/<NNNN>/logs/Player.log`.
- Log markers from the product seam (`Microtools.Log`, format in
  [AGENTS.md](../../../AGENTS.md)): `[MT][…]` — grep these to
  prove what the mod did during a scenario.
- Reports and screenshots: `.rwh/runs/latest/pickle/`.

## Known upstream issue

Workshop RimLogging (RW 1.7) ships `AssemblyVersion 1.0.0.0` while Pickle 7.3
references NuGet RimLogging `4.6.0.0`; .NET 10 binds versions exactly, so
Pickle dies at startup with `Could not load type ... Version=4.6.0.0`.
Workaround applied locally: `lib/net10.0` dll from the RimLogging NuGet 4.6.0
package copied over `rimworks.rimlogging/1.7/Assemblies/RimWorks.RimLogging.dll`
in both `.rwh/mods/` and the synced copy. `rwh clean` or a mod update reverts
it — reapply until upstream ships a fix.

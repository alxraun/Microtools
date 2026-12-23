# Microtools

**Microtools** is a Quality-of-Life mod for RimWorld that simplifies routine actions using a context-aware modifier key (default **R**).

## Reference Sources

Don't guess APIs: read sources at these paths. If a path is missing or empty, decompile/clone it there yourself (ilspycmd, git clone). `.work/references/` is regenerable — never edit, never commit.

| Path | Content |
|---|---|
| `.work/references/rimworld/` | decompiled Assembly-CSharp(-firstpass), keyed by game version |

Answer Verse/Unity API questions from decompiled game code, not from memory.

## Agent Workspace

`.work/` is the agents' scratch directory — use it at your discretion
(references, dumps, experiments, run artifacts). It is fully regenerable:
never reference it from committed files, never edit what you did not create
there without checking, never commit it.

## Log Wire Format

All product logging flows through `Microtools.Log`. Every line is
grep-stable (testing and CI filter on `[MT][`):

```
[MT][frame][tick][Class:Method][LEVEL] event VARIABLES: {k=v, ...}
```

- `frame` — Unity frame; `tick` — game tick (`TickManager.TicksGame`), `-`
  outside play
- `LEVEL` — uppercase `INFO|DEBUG|WARNING|ERROR`; the seam never throttles
  or deduplicates: a missing line means the event did not happen
- `event` — dot-notated token; `VARIABLES: {}` when empty

---
name: microtools-testing
description: Run live RimWorld tests with pytest and rwh, write C# scenarios and diagnose failures.
---

## Rules

- Run Scripts/test.py from the repository root. Never adopt or stop a user's Run.
- Keep one scenario per file. Run serially and clean up changes outside the fixture reset.
- Register sources in rwh.yaml. List dependencies and the tested mod explicitly in mods.yaml, in load order after the test profile.
- Diagnose failures using the numbered log in the summary. Search for exceptions and `[MT][`.

## Reference

```bash
python3 Scripts/test.py
python3 Scripts/test.py --window
python3 Scripts/test.py Tests/direct_haul
python3 Scripts/test.py -k delivery
```

```text
Tests/direct_haul/test_*.csx                 profile test
Tests/compatibility/<packageId>/test_*.csx   test + ordered --with flags
Tests/compatibility/<packageId>/mods.yaml    required
.rwh/runs/<NNNN>/logs/Player.log
.rwh/runs/<NNNN>/pytest/                     optional evidence
```

```yaml
# Tests/compatibility/mehni.pickupandhaul/mods.yaml
with:
  - mehni.pickupandhaul
```

```csharp
#load "../fixtures/direct_haul.csx"

var dh = await DirectHaulFixture.Build();
await dh.Deliver();
Assert.Equal(DirectHaulFixture.Target, dh.Steel.Position);
```

```csharp
// fixtures/flat_8.csx or flat_16.csx
Flat8.Build(); Flat16.Build();  // Task<Flat> with Map, Pawn, Center
// Reuse resets job, loose items and soil. Pawn stays at center.

// fixtures/direct_haul.csx
dh.Order(cell);                 // Pending
await dh.Deliver();             // order and wait for Held
// dh.Pawn, dh.Steel, dh.State, dh.Work, dh.Origin
// DirectHaulFixture.Source, DirectHaulFixture.Target

// lib/assert.csx (included by direct_haul.csx), optional trailing message
Assert.True(ok); Assert.False(ok);
Assert.Equal(expected, actual);
Assert.Null(value); Assert.NotNull(value);
Assert.Empty(items); Assert.Contains(item, items);
```

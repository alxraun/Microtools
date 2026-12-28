---
name: microtools-testing
description: Run live RimWorld tests with pytest and rwh, write C# scenarios and diagnose failures.
---

## Rules

- Run Scripts/test.py from the repository root with --no-window unless visual observation is requested. Never adopt or stop a user's Run.
- Keep one scenario per file. Run serially and clean up changes outside the fixture reset.
- Use a using block for storage fixtures so zones, shelves and carried items are cleaned up even on failure.
- Register sources in rwh.yaml. List dependencies and the tested mod explicitly in mods.yaml, in load order after the test profile.
- Use the numbered Player.log for game exceptions and `[MT][` events. Read the same Run’s pytest log for assertions, timings and RWH output.

## Reference

```bash
python3 Scripts/test.py --no-window
python3 Scripts/test.py              # visible window with observation pauses
python3 Scripts/test.py --no-window Tests/direct_haul
python3 Scripts/test.py --no-window -k delivery
python3 Scripts/test.py --no-window -v     # individual results
python3 Scripts/test.py --no-window -vv    # full failure diagnostics
```

```text
Tests/<feature>/test_*.csx                   profile test
Tests/compatibility/<packageId>/test_*.csx   test + ordered --with flags
Tests/compatibility/<packageId>/mods.yaml    required
.rwh/runs/<NNNN>/logs/Player.log
.rwh/runs/<NNNN>/pytest/pytest.log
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

// fixtures/storage_lens.csx
using (var lens = await StorageLensFixture.Build()) { lens.Refresh(); }

// fixtures/direct_haul_storage_mode.csx
using (var mode = await DirectHaulStorageModeFixture.Build())
{
    mode.Select(mode.Steel);
    mode.Drag((6, 6), (7, 7));  // empty filter
    mode.Click((6, 6));         // allow steel
}

// lib/assert.csx, optional trailing message
Assert.True(ok); Assert.False(ok);
Assert.Equal(expected, actual);
Assert.Null(value); Assert.NotNull(value);
Assert.Empty(items); Assert.Contains(item, items);
```

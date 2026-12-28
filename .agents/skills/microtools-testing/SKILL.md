---
name: microtools-testing
description: Run live RimWorld tests with pytest and rwh, write C# scenarios and diagnose failures.
---

## Rules

- Run Scripts/test.py from the repository root with --no-window unless visual observation is requested. Never adopt or stop a user's Run.
- Keep one scenario per file. Run serially and clean up changes outside the fixture reset.
- Use a using block for storage fixtures so zones, shelves and carried items are cleaned up even on failure.
- Use -m performance for live DPA samples. The runner adds DPA automatically. Keep performance scenarios independent of the rendering implementation. Compare clean commits with the same build, mods and workload. Method timings include nested calls.
- Use -m rendering for pixel tests. An explicit -m replaces the default "not rendering". Compare final pixels against the game with individual instances hidden. Keep the reference independent of the overlay implementation.
- Register sources in rwh.yaml. List dependencies and the tested mod explicitly in mods.yaml, in load order after the test profile.
- Use the numbered Player.log for game exceptions and `[MT][` events. Read the same Run’s pytest log for assertions, timings and RWH output.

## Reference

```bash
python3 Scripts/test.py --no-window
python3 Scripts/test.py              # visible window, same timing as --no-window
python3 Scripts/test.py --no-window Tests/direct_haul
python3 Scripts/test.py --no-window -k delivery
python3 Scripts/test.py --no-window -m rendering
python3 Scripts/test.py --no-window -m performance
python3 Scripts/test.py --no-window -m "rendering and buildings"
python3 Scripts/test.py --no-window -m "rendering and not compatibility" -k shelves
python3 Scripts/test.py --no-window -v     # gameplay results or rendering by category
python3 Scripts/test.py --no-window -vv    # full failure diagnostics
```

```text
Tests/rendering/<category>/test_*.csx                   -m rendering only
Tests/compatibility/<packageId>/rendering/**/test_*.csx
Tests/<feature>/test_*.csx                   profile test
Tests/compatibility/<packageId>/test_*.csx   test + ordered --with flags
Tests/compatibility/<packageId>/mods.yaml    required
.rwh/runs/<NNNN>/logs/Player.log
.rwh/runs/<NNNN>/pytest/pytest.log
.rwh/runs/<NNNN>/screenshots/*.png
.rwh/runs/<NNNN>/pytest/performance/results.csv  # inclusive method timings by phase
.rwh/runs/<NNNN>/pytest/performance/metadata.json  # revision, workload and frame times before DPA starts
.rwh/runs/<NNNN>/pytest/rendering/results.csv  # one row per measurement, IoU in [0, 1]
.rwh/runs/<NNNN>/pytest/rendering/<category>/<scenario>/*.png  red missing, green excess, blue common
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
var world = await Flat16.Build();  // Map, Center, no pawn by default
var pawn = world.SpawnPawn();      // optional (x, z), defaults to Center
// DH uses Flat8.Build(reuseColonist: true) to retain one colonist.

// fixtures/direct_haul.csx
dh.Order(cell);                 // Pending
await dh.Deliver();             // order and wait for Held
// dh.Pawn, dh.Steel, dh.State, dh.Work, dh.Origin
// DirectHaulFixture.Source, DirectHaulFixture.Target

// fixtures/rendering.csx — automatic batches
using (var scene = await Rendering.Build())
{
    scene.Add("Steel", count: 20);
    scene.Add("Bed", stuff: "WoodLog", rotation: Rot4.East);
    scene.AddPawn("Hare");
    await scene.Measure();  // 11, 15, 20, 25
    // Alternatively use AddGroup((x, z) => new Thing[] { ... }, pitch: 4).
    // Equal slot counts, one cell per group. Keep explicit Group placement separate.
}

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

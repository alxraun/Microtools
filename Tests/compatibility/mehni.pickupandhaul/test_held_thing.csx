#load "../../fixtures/direct_haul.csx"

// SandFox (Workshop, 18 Apr): PUAH must not unload held steel with ordinary wood.
var h = await DirectHaulFixture.Build();
var pawn = h.Pawn;
foreach (var work in DefDatabase<WorkTypeDef>.AllDefsListForReading)
    RwhPawns.SetWork(pawn, work, 0);
RwhPawns.SetWork(pawn, WorkTypeDefOf.Hauling, 1);
var zone = new Zone_Stockpile(StorageSettingsPreset.DefaultStockpile, pawn.Map.zoneManager);
pawn.Map.zoneManager.RegisterZone(zone);
zone.AddCell(new IntVec3(4, 0, 3));
zone.AddCell(new IntVec3(5, 0, 3));
var wood = RwhThings.Spawn("WoodLog", new IntVec3(4, 0, 5));
await h.Deliver();

var haul = await RwhTime.Play(12000, () => wood.Spawned && zone.cells.Contains(wood.Position), speed: TimeSpeed.Ultrafast, checkEvery: 10);
Assert.True(haul.Reached, $"Wood not delivered after {haul.Ticks} ticks. {RwhPawns.Info(pawn)}");
Assert.False(RwhThings.Find(defName: "Steel").Any(t => zone.cells.Contains(t.Position)), "PUAH unloaded held steel");
Assert.True(h.Steel.Spawned && h.Steel.Position == DirectHaulFixture.Target, $"Held steel moved to {h.Steel.Position}");
Assert.True(h.State.AllHeldThings.Contains(h.Steel), "Steel lost Held status");

// parents: @.frostline/graph/s-testing.xml
#load "../../.agents/skills/rwh/lib/RwhGame.csx"
#load "../../.agents/skills/rwh/lib/RwhTime.csx"
#load "../../.agents/skills/rwh/lib/RwhPawns.csx"
#load "../../.agents/skills/rwh/lib/RwhThings.csx"

record Flat(Map Map, Pawn Pawn)
{
    public IntVec3 Center => Map.Center;
    static bool Visible => !Environment.GetCommandLineArgs().Contains("-Headless");

    public static Task Observe() => Visible ? Task.Delay(750, Rwh.CancellationToken) : Task.CompletedTask;

    public static async Task<Flat> Build(int size)
    {
        var map = Current.Game?.CurrentMap;
        Pawn pawn;
        if (map == null || map.generatorDef?.defName != "RwhFlat" ||
            map.Size.x != size || map.Size.z != size || map.zoneManager.AllZones.Any() ||
            map.mapPawns.FreeColonistsSpawned.Count != 1)
        {
            map = await RwhGame.Start(size: new IntVec2(size, size));
            // Backstories can disable hauling even after all health conditions are removed.
            pawn = PawnGenerator.GeneratePawn(new PawnGenerationRequest(
                PawnKindDefOf.Colonist, Faction.OfPlayer, fixedBiologicalAge: 25,
                validatorPreGear: p => !p.WorkTypeIsDisabled(WorkTypeDefOf.Hauling)));
            GenSpawn.Spawn(pawn, map.Center, map);
            foreach (var h in pawn.health.hediffSet.hediffs.ToList()) pawn.health.RemoveHediff(h);
            pawn.Notify_DisabledWorkTypesChanged();
        }
        else
        {
            RwhTime.Pause();
            pawn = RwhPawns.List().Single();
            RwhPawns.ClearJob(pawn);
            pawn.pather.StopDead();
            foreach (var item in map.listerThings.AllThings.Where(t => t.def.category == ThingCategory.Item).ToList())
                item.Destroy();
            foreach (var cell in map.AllCells)
                if (map.terrainGrid.TerrainAt(cell) != TerrainDefOf.Soil)
                    map.terrainGrid.SetTerrain(cell, TerrainDefOf.Soil);
        }
        if (pawn.Position != map.Center || pawn.carryTracker.CarriedThing != null)
            throw new Exception("Dirty flat fixture: " + RwhPawns.Info(pawn));
        if (Visible) Find.CameraDriver.JumpToCurrentMapLoc(map.Center);
        return new Flat(map, pawn);
    }
}

// parents: @.frostline/graph/s-testing.xml
#load "../../.agents/skills/rwh/lib/RwhGame.csx"
#load "../../.agents/skills/rwh/lib/RwhTime.csx"
#load "../../.agents/skills/rwh/lib/RwhPawns.csx"
#load "../../.agents/skills/rwh/lib/RwhThings.csx"

record Flat(Map Map)
{
    public IntVec3 Center => Map.Center;
    static bool Visible => !Environment.GetCommandLineArgs().Contains("-NoWindow");

    public Pawn SpawnPawn((int x, int z)? at = null)
    {
        var cell = at is { } c ? new IntVec3(c.x, 0, c.z) : Center;
        // Backstories can disable hauling even after all health conditions are removed.
        var pawn = PawnGenerator.GeneratePawn(new PawnGenerationRequest(
            PawnKindDefOf.Colonist, Faction.OfPlayer, fixedBiologicalAge: 25,
            validatorPreGear: p => !p.WorkTypeIsDisabled(WorkTypeDefOf.Hauling)));
        GenSpawn.Spawn(pawn, cell, Map);
        foreach (var h in pawn.health.hediffSet.hediffs.ToList()) pawn.health.RemoveHediff(h);
        pawn.Notify_DisabledWorkTypesChanged();
        return pawn;
    }

    public static async Task<Flat> Build(int size, bool reuseColonist = false)
    {
        var map = Current.Game?.CurrentMap;
        if (map == null || map.generatorDef?.defName != "RwhFlat" ||
            map.Size.x != size || map.Size.z != size || map.zoneManager.AllZones.Any())
            map = await RwhGame.Start(size: new IntVec2(size, size));

        RwhTime.Pause();
        var retained = reuseColonist ? map.mapPawns.FreeColonistsSpawned.FirstOrDefault() : null;
        foreach (var pawn in map.mapPawns.AllPawnsSpawned.ToList())
        {
            if (pawn != retained) { pawn.Destroy(); continue; }
            RwhPawns.ClearJob(pawn);
            pawn.pather.StopDead();
            if (pawn.Position != map.Center || pawn.carryTracker.CarriedThing != null)
                throw new Exception("Dirty flat fixture: " + RwhPawns.Info(pawn));
        }
        foreach (var item in map.listerThings.AllThings.Where(t => t.def.category == ThingCategory.Item).ToList())
            item.Destroy();
        foreach (var cell in map.AllCells)
            if (map.terrainGrid.TerrainAt(cell) != TerrainDefOf.Soil)
                map.terrainGrid.SetTerrain(cell, TerrainDefOf.Soil);
        if (Visible) Find.CameraDriver.JumpToCurrentMapLoc(map.Center);
        return new Flat(map);
    }
}

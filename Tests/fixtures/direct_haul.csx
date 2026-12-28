// parents: @.frostline/graph/s-testing.xml
#load "flat_8.csx"
#load "../lib/assert.csx"

using Microtools;
using Microtools.Features.DirectHaul;
using System.Reflection;

class DirectHaulFixture
{
    public IntVec3 Origin => Pawn.Map.Center;
    public static readonly IntVec3 Source = new(3, 0, 4);
    public static readonly IntVec3 Target = new(5, 0, 4);
    public Pawn Pawn;
    public Thing Steel;
    public ThingStateManager State;
    public WorkGiver_DirectHaul Work = new();

    public static async Task<DirectHaulFixture> Build()
    {
        var world = await Flat8.Build(reuseColonist: true);
        var pawn = world.Map.mapPawns.FreeColonistsSpawned.SingleOrDefault() ?? world.SpawnPawn();
        var map = world.Map;
        // GenPath resolves ClosestTouch to Touch on standable cells with cost > 30.
        foreach (var cell in new[] { Source, Target })
            map.terrainGrid.SetTerrain(cell, TerrainDef.Named("WaterMovingChestDeep"));
        var state = map.GetMicrotoolsMapComponent().DirectHaul.ThingStateManager;
        Assert.Empty(state.AllTrackedThings);
        Assert.Empty(state.PendingTargetCells);
        var steel = RwhThings.Spawn(ThingDefOf.Steel, Source, 3);
        return new DirectHaulFixture { Pawn = pawn, State = state, Steel = steel };
    }

    public void Order(IntVec3 cell) =>
        typeof(ThingStateManager).GetMethod("SetPending", BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(State, new object[] { Steel, (LocalTargetInfo)cell });

    public async Task Deliver()
    {
        Order(Target);
        var job = Work.JobOnThing(Pawn, Steel) ?? throw new Exception("No haul job for pending steel");
        RwhPawns.SetJob(Pawn, job);
        for (int i = 0; i < 10 && State.GetStatus(Steel) != DirectHaulStatus.Held; i++)
        {
            await RwhTime.Step(1);
            if (Pawn.Position != Origin) throw new Exception($"Pawn walked to {Pawn.Position}");
        }
        if (Pawn.Position != Origin || !Steel.Spawned || State.GetStatus(Steel) != DirectHaulStatus.Held)
            throw new Exception($"Expected Held without walking, got {State.GetStatus(Steel)} at {Steel.Position}. " + RwhPawns.Info(Pawn));
    }
}

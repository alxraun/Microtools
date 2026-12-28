// parents: @.frostline/graph/s-testing.xml
#load "../../fixtures/rendering.csx"

using (var scene = await Rendering.Build())
{
    foreach (var facing in new[] { Rot4.North, Rot4.South, Rot4.East, Rot4.West })
        scene.AddGroup((x, z) =>
        {
            var pawn = scene.SpawnPawn(x, z);
            pawn.equipment.DestroyAllEquipment();
            pawn.equipment.AddEquipment((ThingWithComps)ThingMaker.MakeThing(ThingDef.Named("Gun_BoltActionRifle")));
            pawn.drafter.Drafted = true;
            RwhPawns.SetJob(pawn, JobMaker.MakeJob(JobDefOf.Wait_Combat));
            pawn.Rotation = facing;
            if (pawn.CurJob == null || pawn.CurJob.def.neverShowWeapon ||
                !PawnRenderUtility.CarryWeaponOpenly(pawn))
                throw new Exception("Expected a visible weapon");
            return new Thing[] { pawn };
        }, 6);
    await scene.Measure();
}

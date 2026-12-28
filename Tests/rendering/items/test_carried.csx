// parents: @.frostline/graph/s-testing.xml
#load "../../fixtures/rendering.csx"

using (var scene = await Rendering.Build())
{
    foreach (var facing in new[] { Rot4.North, Rot4.East, Rot4.South, Rot4.West })
        scene.AddGroup((x, z) =>
        {
            var pawn = scene.SpawnPawn(x, z);
            pawn.Rotation = facing;
            // The north-facing carrier can completely obscure small stacks.
            string name = facing == Rot4.North ? "Gun_BoltActionRifle" : "Steel";
            var item = scene.Spawn(name, x, z);
            if (pawn.carryTracker.TryStartCarry(item, 1, reserve: false) != 1)
                throw new Exception($"Cannot carry {name}");
            return new[] { item };
        });
    await scene.Measure();
}

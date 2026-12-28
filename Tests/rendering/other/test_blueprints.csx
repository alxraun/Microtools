// parents: @.frostline/graph/s-testing.xml
#load "../../fixtures/rendering.csx"

using (var scene = await Rendering.Build())
{
    foreach (string name in new[] { "Wall", "Stool", "Shelf" })
        scene.AddGroup((x, z) =>
        {
            var plan = GenConstruct.PlaceBlueprintForBuild(ThingDef.Named(name), new IntVec3(x, 0, z),
                scene.Map, Rot4.North, Faction.OfPlayer, ThingDefOf.Steel);
            return new[] { scene.Track(plan) };
        });
    await scene.Measure();
}

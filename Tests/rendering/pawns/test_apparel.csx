// parents: @.frostline/graph/s-testing.xml
#load "../../fixtures/rendering.csx"

using (var scene = await Rendering.Build())
{
    foreach (string name in new[] { "Apparel_CowboyHat", "Apparel_Parka" })
        scene.AddGroup((x, z) =>
        {
            var pawn = scene.SpawnPawn(x, z);
            pawn.apparel.Wear((Apparel)ThingMaker.MakeThing(ThingDef.Named(name), ThingDefOf.Cloth),
                              dropReplacedApparel: false);
            pawn.Rotation = Rot4.South;
            return new Thing[] { pawn };
        }, 6);
    await scene.Measure();
}

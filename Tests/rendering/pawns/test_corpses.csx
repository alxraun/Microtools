// parents: @.frostline/graph/s-testing.xml
#load "../../fixtures/rendering.csx"

using (var scene = await Rendering.Build())
{
    foreach (string kind in new[] { "Hare", "Muffalo" })
        scene.AddGroup((x, z) =>
        {
            var animal = scene.SpawnPawn(x, z, kind);
            animal.Kill(null);
            return new[] { scene.Track(animal.Corpse ?? throw new Exception("Missing corpse")) };
        }, 6);
    await scene.Measure();
}

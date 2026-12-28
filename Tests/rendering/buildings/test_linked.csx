// parents: @.frostline/graph/s-testing.xml
#load "../../fixtures/rendering.csx"

using (var scene = await Rendering.Build())
{
    scene.AddGroup((x, z) =>
    {
        scene.Spawn("Wall", x - 1, z, stuff: "Steel");
        scene.Spawn("Wall", x + 1, z, stuff: "Steel");
        return new[] { scene.Spawn("Wall", x, z, stuff: "Steel") };
    }, 6);
    await scene.Measure();
}

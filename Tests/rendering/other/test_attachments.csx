// parents: @.frostline/graph/s-testing.xml
#load "../../fixtures/rendering.csx"

using (var scene = await Rendering.Build())
{
    scene.AddGroup((x, z) =>
    {
        var fire = (Fire)scene.Spawn("Fire", x, z);
        fire.fireSize = 1f;
        return new Thing[] { fire };
    });
    await scene.Measure();
}

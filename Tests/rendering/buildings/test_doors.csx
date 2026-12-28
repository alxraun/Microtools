// parents: @.frostline/graph/s-testing.xml
#load "../../fixtures/rendering.csx"

using (var scene = await Rendering.Build())
{
    scene.Add("Door", stuff: "WoodLog", rotation: Rot4.North);
    scene.Add("Door", stuff: "Steel", rotation: Rot4.East);
    await scene.Measure();
}

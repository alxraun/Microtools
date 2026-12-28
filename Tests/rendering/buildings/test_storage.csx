// parents: @.frostline/graph/s-testing.xml
#load "../../fixtures/rendering.csx"

using (var scene = await Rendering.Build())
{
    foreach (var facing in new[] { Rot4.North, Rot4.East, Rot4.South, Rot4.West })
    {
        scene.Add("Shelf", stuff: "Steel", rotation: facing);
        scene.Add("ShelfSmall", stuff: "WoodLog", rotation: facing);
    }
    await scene.Measure();
}

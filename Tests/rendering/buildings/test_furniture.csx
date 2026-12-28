// parents: @.frostline/graph/s-testing.xml
#load "../../fixtures/rendering.csx"

using (var scene = await Rendering.Build())
{
    foreach (var facing in new[] { Rot4.North, Rot4.East, Rot4.South, Rot4.West })
        foreach (string name in new[] { "Bed", "Stool", "Dresser", "Table1x2c" })
            scene.Add(name, stuff: "WoodLog", rotation: facing);
    await scene.Measure();
}

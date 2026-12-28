// parents: @.frostline/graph/s-testing.xml
#load "../../fixtures/rendering.csx"

using (var scene = await Rendering.Build())
{
    foreach (string name in new[] { "Steel", "Gold", "WoodLog", "RawCorn" })
        foreach (int count in new[] { 1, 2, 20, 75 })
            scene.Add(name, count);
    await scene.Measure();
}

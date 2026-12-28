// parents: @.frostline/graph/s-testing.xml
#load "../../fixtures/rendering.csx"

using (var scene = await Rendering.Build())
{
    foreach (string name in new[]
    {
        "Novel", "TextBook", "Schematic"
    }) scene.Add(name);
    await scene.Measure();
}

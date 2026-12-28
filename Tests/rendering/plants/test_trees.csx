// parents: @.frostline/graph/s-testing.xml
#load "../../fixtures/rendering.csx"

using (var scene = await Rendering.Build())
{
    foreach (string name in new[]
    {
        "Plant_TreeOak", "Plant_TreePine"
    }) scene.Add(name);
    await scene.Measure();
}

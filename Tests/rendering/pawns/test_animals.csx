// parents: @.frostline/graph/s-testing.xml
#load "../../fixtures/rendering.csx"

using (var scene = await Rendering.Build())
{
    foreach (string name in new[]
    {
        "Hare", "Muffalo", "Elephant", "Chicken"
    }) scene.AddPawn(name);
    await scene.Measure();
}

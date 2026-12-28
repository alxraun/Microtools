// parents: @.frostline/graph/s-testing.xml
#load "../../fixtures/rendering.csx"

using (var scene = await Rendering.Build())
{
    foreach (string name in new[] { "MealSimple", "MealFine", "MealLavish", "MealSurvivalPack" })
        foreach (int count in new[] { 1, 2, 5, 10 })
            scene.Add(name, count);
    await scene.Measure();
}

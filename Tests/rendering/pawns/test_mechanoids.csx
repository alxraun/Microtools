// parents: @.frostline/graph/s-testing.xml
#load "../../fixtures/rendering.csx"

using (var scene = await Rendering.Build())
{
    foreach (string name in new[]
    {
        "Mech_Lancer", "Mech_Scyther"
    }) scene.AddPawn(name);
    await scene.Measure();
}

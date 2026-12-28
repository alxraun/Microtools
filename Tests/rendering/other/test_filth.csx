// parents: @.frostline/graph/s-testing.xml
#load "../../fixtures/rendering.csx"

using (var scene = await Rendering.Build())
{
    scene.Add("Filth_Dirt");
    scene.Add("Filth_Blood");
    scene.Add("Filth_AnimalFilth");
    await scene.Measure();
}

// parents: @.frostline/graph/s-testing.xml
#load "../../fixtures/rendering.csx"

using (var scene = await Rendering.Build())
{
    // Both vanilla items that use MapMeshAndRealTime.
    scene.Add("ActiveDropPod");
    scene.Add("ActiveDropPodMechanoid");
    await scene.Measure();
}

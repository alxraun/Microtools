// parents: @.frostline/graph/m-render-tap.xml
#load "../fixtures/storage.csx"
using Microtools.Graphics;

using (var scene = new StorageFixture(await Flat16.Build()))
{
    Find.CameraDriver.JumpToCurrentMapLoc(scene.Steel.Position);
    int calls = 0;
    var marker = Shader.PropertyToID("_MicrotoolsTestMarker");
    using var renderer = new ThingOverlayRenderer((properties, original) =>
    {
        Assert.Equal(0f, properties.GetFloat(marker));
        properties.SetFloat(marker, 1f);
        properties.SetColor("_Color", Color.red);
        calls++;
    });
    renderer.Draw(scene.Steel, ShaderDatabase.Cutout);
    Assert.Equal(0, calls);
    using (ThingRenderTap.Acquire())
    {
        await Rwh.WaitFrames(2);
        var part = ThingRenderTap.Data[scene.Steel].Parts[0];
        var shader = part.Material.shader;
        var color = part.Material.color;
        var matrix = part.Matrix;
        renderer.Draw(scene.Steel, ShaderDatabase.Cutout);
        renderer.Draw(scene.Wood, ShaderDatabase.Cutout, 0f);
        Assert.True(calls >= 2);
        Assert.Equal(shader, part.Material.shader);
        Assert.Equal(color, part.Material.color);
        Assert.Equal(matrix, ThingRenderTap.Data[scene.Steel].Parts[0].Matrix);
        int before = calls;
        renderer.Draw(scene.Steel, ShaderDatabase.Cutout, effectRevision: 1);
        renderer.Draw(scene.Steel, ShaderDatabase.Cutout, effectRevision: 1);
        Assert.Equal(before + 1, calls);
        renderer.Draw(scene.Steel, ShaderDatabase.Cutout, effectRevision: 2);
        Assert.Equal(before + 2, calls);
        renderer.Draw(scene.Steel, ShaderDatabase.Cutout);
        Assert.Equal(before + 3, calls);
        Assert.True(part.Material != null && part.Mesh != null);

        renderer.Draw(scene.Steel, ShaderDatabase.Cutout, effectRevision: 3);
        await Rwh.WaitFrames(3);
        renderer.Draw(scene.Steel, ShaderDatabase.Cutout, effectRevision: 3);
        Assert.Equal(before + 4, calls);

        // The same target and effect now have a dynamic draw instead of a static one.
        var pawn = scene.SpawnPawn();
        Assert.Equal(1, pawn.carryTracker.TryStartCarry(scene.Steel, 1, reserve: false));
        await Rwh.WaitFrames(3);
        renderer.Draw(scene.Steel, ShaderDatabase.Cutout, effectRevision: 3);
        Assert.True(calls > before + 4);
        renderer.Dispose();
        int disposedCalls = calls;
        renderer.Draw(scene.Steel, ShaderDatabase.Cutout, effectRevision: 4);
        Assert.Equal(disposedCalls, calls);
    }
}

// parents: @.frostline/graph/m-render-tap.xml
#load "../fixtures/storage.csx"
using Tap = Microtools.Graphics.ThingRenderTap;

bool Installed()
{
    var harmony = AppDomain.CurrentDomain.GetAssemblies()
        .Select(a => a.GetType("HarmonyLib.Harmony")).First(t => t != null);
    return (bool)harmony.GetMethod("HasAnyPatches").Invoke(null, new object[] { "Alx.Microtools.RenderTap" });
}

Assert.True(Installed());
using (var scene = new StorageFixture(await Flat16.Build()))
{
    Find.CameraDriver.JumpToCurrentMapLoc(scene.Steel.Position);
    await Rwh.WaitFrames(2);
    Assert.Equal(0, Tap.Data.Count);
    using (var first = Tap.Acquire())
    using (var second = Tap.Acquire())
    {
        await Rwh.WaitFrames(2);
        Assert.True(Tap.Data[scene.Steel].Parts.Count > 0);
        var mesh = Tap.Data[scene.Steel].Parts[0].Mesh;
        await Rwh.WaitFrames(3);
        Assert.True(object.ReferenceEquals(mesh, Tap.Data[scene.Steel].Parts[0].Mesh));
        first.Dispose();
        first.Dispose();
        Assert.True(Installed());
        await Rwh.WaitFrames(2);
        Assert.True(Tap.Data.ContainsKey(scene.Steel));
        var pawn = scene.SpawnPawn();
        Assert.Equal(1, pawn.carryTracker.TryStartCarry(scene.Steel, 1, reserve: false));
        await Rwh.WaitFrames(2);
        Assert.True(Tap.Data.ContainsKey(pawn));
        var carriedParts = Tap.Data[scene.Steel].Parts.Count;
        await Rwh.WaitFrames(3);
        Assert.Equal(carriedParts, Tap.Data[scene.Steel].Parts.Count);
        Assert.True(Tap.Data.ContainsKey(scene.Steel));
        scene.Wood.Destroy();
        await Rwh.WaitFrames(2);
        Assert.False(Tap.Data.ContainsKey(scene.Wood));
    }
    Assert.Equal(0, Tap.Data.Count);
    await Rwh.WaitFrames(2);
    Assert.Equal(0, Tap.Data.Count);
    using (Tap.Acquire())
    {
        await Rwh.WaitFrames(2);
        Assert.True(Tap.Data.ContainsKey(scene.Steel));
    }
    Assert.Equal(0, Tap.Data.Count);
}

// A pending overlay is still a client until the graphics manager actually releases it.
using (var scene = new StorageFixture(await Flat16.Build()))
{
    var manager = new Microtools.Graphics.GraphicsManager();
    var overlay = new Microtools.Features.StorageLens.GraphicObject_ThingOverlay(scene.Steel);
    try
    {
        using (Tap.Acquire())
        {
            manager.RegisterGraphicObject(overlay);
            manager.UnregisterGraphicObject(overlay.Key);
        }
        Assert.True(Installed());
        await Rwh.WaitFrames(2);
        Assert.True(Tap.Data.ContainsKey(scene.Steel));
        manager.RegisterGraphicObject(overlay);
        manager.UpdateGraphicObjects();
        manager.RenderGraphicObjects();
    }
    finally { manager.Clear(); }
    Assert.True(Installed());
    Assert.Equal(0, Tap.Data.Count);
}

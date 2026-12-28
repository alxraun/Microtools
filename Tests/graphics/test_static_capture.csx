// parents: @.frostline/graph/m-render-tap.xml
#load "../fixtures/flat.csx"
#load "../lib/assert.csx"
using Tap = Microtools.Graphics.ThingRenderTap;

var world = await Flat.Build(96);
var camera = Find.CameraDriver;
var previous = Find.Camera.transform.position;
var size = camera.RootSize;
var items = new List<Thing>();
try
{
    // Several identical stacks on both sides of the x=34 section boundary.
    for (int x = 30; x < 38; x++)
        for (int z = 42; z < 50; z++)
            items.Add(RwhThings.Spawn("Steel", new IntVec3(x, 0, z)));
    camera.SetRootPosAndSize(new Vector3(34, 0, 46), 11);
    await Rwh.WaitFrames(20);
    using var session = Tap.Acquire();
    await Rwh.WaitFrames(3);
    var group = items.GroupBy(t => Tap.Data[t].Parts[0].Mesh)
        .First(g => g.Any(t => t.Position.x < 34) && g.Any(t => t.Position.x >= 34));
    var left = group.First(t => t.Position.x < 34);
    var right = group.First(t => t.Position.x >= 34);
    Assert.False(Tap.Data[left].Parts[0].Matrix.Equals(Tap.Data[right].Parts[0].Matrix));
    left.Destroy();
    await Rwh.WaitFrames(3);
    Assert.False(Tap.Data.ContainsKey(left));
    Assert.True(group.Key != null && object.ReferenceEquals(group.Key, Tap.Data[right].Parts[0].Mesh));

    camera.JumpToCurrentMapLoc(new IntVec3(85, 0, 46));
    await Rwh.WaitFrames(12);
    Assert.False(Tap.Data.ContainsKey(right));
    camera.JumpToCurrentMapLoc(right.Position);
    await Rwh.WaitFrames(12);
    Assert.True(Tap.Data.ContainsKey(right));
}
finally
{
    foreach (var item in items) if (!item.Destroyed) item.Destroy();
    camera.SetRootPosAndSize(previous, size);
}

// parents: @.frostline/graph/s-testing.xml
#load "../../fixtures/rendering.csx"

using (var scene = await Rendering.Build())
{
    scene.AddGroup((x, z) =>
    {
        var mote = (Mote)scene.Spawn("Mote_StoneBit", x, z);
        mote.exactPosition = mote.Position.ToVector3ShiftedWithAltitude(mote.def.altitudeLayer);
        mote.ForceSpawnTick(Find.TickManager.TicksGame - 10);
        return new Thing[] { mote };
    });
    await scene.Measure();
}

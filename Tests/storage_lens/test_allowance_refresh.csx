// parents: @.frostline/graph/m-storage-lens-core.xml
#load "../fixtures/storage_lens.csx"

using (var lens = await StorageLensFixture.Build())
{
    lens.Refresh();
    var states = lens.State.AllowanceStatesForSelectedStorage;
    Assert.False(states[lens.Steel.def]);

    lens.Allow(lens.Storage, lens.Steel);
    lens.Refresh();
    Assert.True(states[lens.Steel.def]);
    Assert.False(states[lens.Wood.def]);
    await Flat.Observe();
}

// parents: @.frostline/graph/m-storage-lens-core.xml
#load "../fixtures/storage_lens.csx"

using (var lens = await StorageLensFixture.Build())
{
    var second = lens.Spawn("Steel", (8, 9));
    await Rwh.WaitFrames(2);
    lens.Refresh();

    var visible = lens.State.StorableForSelectedStorageInView;
    Assert.Contains(lens.Steel, visible);
    Assert.Contains(second, visible);
    Assert.Equal(2, lens.State.AllowanceStatesForSelectedStorage.Count);
    Assert.False(lens.State.AllowanceStatesForSelectedStorage[lens.Steel.def]);
}

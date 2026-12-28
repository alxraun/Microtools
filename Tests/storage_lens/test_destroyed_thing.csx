// parents: @.frostline/graph/m-storage-lens-core.xml
#load "../fixtures/storage_lens.csx"

using (var lens = await StorageLensFixture.Build())
{
    lens.Refresh();
    Assert.Contains(lens.Steel, lens.State.StorableForSelectedStorageInView);
    lens.Steel.Destroy();
    lens.Refresh();

    Assert.False(lens.State.StorableForSelectedStorageInView.Contains(lens.Steel));
    Assert.False(lens.State.AllowanceStatesForSelectedStorage.ContainsKey(lens.Steel.def));
    Assert.Contains(lens.Wood, lens.State.StorableForSelectedStorageInView);
    await Flat.Observe();
}

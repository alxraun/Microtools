// parents: @.frostline/graph/m-storage-lens-core.xml
#load "../fixtures/storage_lens.csx"

using (var lens = await StorageLensFixture.Build())
{
    Assert.Equal(1, lens.Pawn.carryTracker.TryStartCarry(lens.Steel, 1, reserve: false));
    Assert.False(lens.Steel.Spawned);
    lens.Refresh();

    Assert.Contains(lens.Steel, lens.State.StorableForSelectedStorageInView);
    Assert.False(lens.State.AllowanceStatesForSelectedStorage[lens.Steel.def]);
    await Flat.Observe();
}

// parents: @.frostline/graph/m-storage-mode-zone-edit.xml
#load "../fixtures/direct_haul_storage_mode.csx"

using (var mode = await DirectHaulStorageModeFixture.Build())
{
    var shelf = mode.Shelf((6, 6));
    mode.Select(mode.Steel);
    mode.Click((6, 6));
    Assert.True(mode.Allows(shelf, mode.Steel));
    mode.Click((6, 6));
    Assert.False(mode.Allows(shelf, mode.Steel));
    await Flat.Observe();
}

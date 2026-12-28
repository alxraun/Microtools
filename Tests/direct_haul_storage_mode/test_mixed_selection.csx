// parents: @.frostline/graph/m-storage-mode-zone-edit.xml
#load "../fixtures/direct_haul_storage_mode.csx"

using (var mode = await DirectHaulStorageModeFixture.Build())
{
    var zone = mode.Stockpile((6, 6), (7, 7));
    mode.Allow(zone, mode.Steel);
    mode.Select(mode.Steel, mode.Wood);
    mode.Click((6, 6));

    Assert.True(mode.Allows(zone, mode.Steel));
    Assert.True(mode.Allows(zone, mode.Wood));
    await Flat.Observe();
}

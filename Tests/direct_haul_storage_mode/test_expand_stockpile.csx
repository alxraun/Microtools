// parents: @.frostline/graph/m-storage-mode-zone-edit.xml
#load "../fixtures/direct_haul_storage_mode.csx"

using (var mode = await DirectHaulStorageModeFixture.Build())
{
    var zone = mode.Stockpile((6, 6), (7, 7));
    mode.Allow(zone, mode.Steel);
    mode.Select(mode.Wood);
    mode.Drag((6, 6), (8, 8));

    Assert.Equal(zone, mode.Stockpiles.Single());
    Assert.Equal(9, zone.cells.Count);
    Assert.Contains(StorageFixture.Cell((8, 8)), zone.cells);
    Assert.Equal(mode.Steel.def, zone.settings.filter.AllowedThingDefs.Single());
    await Flat.Observe();
}

// parents: @.frostline/graph/m-storage-mode-zone-edit.xml
#load "../fixtures/direct_haul_storage_mode.csx"

using (var mode = await DirectHaulStorageModeFixture.Build())
{
    var zone = mode.Stockpile((6, 6), (7, 7));
    mode.Select(mode.Steel);
    mode.Click((8, 6));

    Assert.Equal(zone, mode.Stockpiles.Single());
    Assert.Equal(4, zone.cells.Count);
    Assert.Empty(zone.settings.filter.AllowedThingDefs);
    await Flat.Observe();
}

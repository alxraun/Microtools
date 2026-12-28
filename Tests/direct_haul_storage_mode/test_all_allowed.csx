// parents: @.frostline/graph/m-storage-mode-zone-edit.xml
#load "../fixtures/direct_haul_storage_mode.csx"

using (var mode = await DirectHaulStorageModeFixture.Build())
{
    var zone = mode.Stockpile((6, 6), (7, 7));
    mode.Allow(zone, mode.Steel);
    mode.Allow(zone, mode.Wood);
    mode.Select(mode.Steel, mode.Wood);
    mode.Click((6, 6));

    Assert.Empty(zone.settings.filter.AllowedThingDefs);
    await Flat.Observe();
}

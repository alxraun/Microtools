// parents: @.frostline/graph/m-storage-mode-zone-edit.xml
#load "../fixtures/direct_haul_storage_mode.csx"

using (var mode = await DirectHaulStorageModeFixture.Build())
{
    mode.Select(mode.Steel);
    mode.Drag((3, 3), (6, 6));

    var zone = mode.Stockpiles.Single();
    Assert.Equal(4, zone.cells.Count);
    Assert.True(zone.cells.All(c => c.x >= 5 && c.x <= 6 && c.z >= 5 && c.z <= 6));
    await Flat.Observe();
}

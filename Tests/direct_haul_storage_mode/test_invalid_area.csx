// parents: @.frostline/graph/m-storage-mode-zone-edit.xml
#load "../fixtures/direct_haul_storage_mode.csx"

using (var mode = await DirectHaulStorageModeFixture.Build())
{
    mode.Select(mode.Steel);
    mode.Drag((1, 1), (4, 4));
    Assert.Empty(mode.Stockpiles);

    // A non-empty rectangle with no usable cells must leave no registered zone.
    foreach (var x in new[] { 6, 7 })
        mode.Map.terrainGrid.SetTerrain(StorageFixture.Cell((x, 6)), TerrainDefOf.WaterDeep);
    mode.Drag((6, 6), (7, 6));
    Assert.Empty(mode.Stockpiles);
    await Flat.Observe();
}

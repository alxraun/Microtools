// parents: @.frostline/graph/m-storage-mode-zone-edit.xml
#load "../fixtures/direct_haul_storage_mode.csx"

using (var mode = await DirectHaulStorageModeFixture.Build())
{
    var other = mode.Stockpile((8, 6), (9, 7));
    mode.Select(mode.Steel);
    mode.Drag((6, 6), (8, 7));

    var created = mode.Stockpiles.Single(z => z != other);
    Assert.Equal(4, other.cells.Count);
    Assert.Equal(4, created.cells.Count);
    Assert.True(created.cells.All(c => c.x < 8));
    Assert.Contains(StorageFixture.Cell((8, 6)), other.cells);
    await Flat.Observe();
}

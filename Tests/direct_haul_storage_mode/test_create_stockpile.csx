// parents: @.frostline/graph/m-storage-mode-zone-edit.xml
#load "../fixtures/direct_haul_storage_mode.csx"

using (var mode = await DirectHaulStorageModeFixture.Build())
{
    mode.Select(mode.Steel, mode.Wood);
    mode.Drag((6, 6), (8, 8));
    var zone = mode.Stockpiles.Single();
    Assert.Equal(9, zone.cells.Count);
    Assert.True(zone.cells.All(c => c.x >= 6 && c.x <= 8 && c.z >= 6 && c.z <= 8));
    Assert.Empty(zone.settings.filter.AllowedThingDefs);

    // The same selection configures the new stockpile on the next click.
    await Flat.Observe();
    mode.Click((7, 7));
    Assert.True(zone.settings.filter.AllowedThingDefs.ToHashSet().SetEquals(new[] { mode.Steel.def, mode.Wood.def }));
    await Flat.Observe();
}

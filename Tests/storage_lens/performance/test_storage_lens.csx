// parents: @.frostline/graph/s-storage-lens.xml
#load "../../fixtures/performance.csx"
using Microtools;
using Microtools.Features.StorageLens;

var world = await Performance.Build();
var component = world.Map.GetMicrotoolsMapComponent();
var lens = component.StorageLens;
var storage = new Zone_Stockpile(StorageSettingsPreset.DefaultStockpile, world.Map.zoneManager);
world.Map.zoneManager.RegisterZone(storage);
try
{
    storage.AddCell(world.Center);
    Find.Selector.ClearSelection();
    Find.Selector.Select(storage, false);
    async Task Activate()
    {
        await Rwh.Keyboard.Down(KeyCode.R);
        await Rwh.WaitFrames(2);
        if (!lens.IsActive || lens.State.SelectedStorage != storage)
            throw new Exception("Storage Lens did not activate");
    }
    async Task Deactivate()
    {
        await Rwh.Keyboard.Up(KeyCode.R);
        await Rwh.WaitFrames(2);
        if (lens.IsActive) throw new Exception("Storage Lens did not deactivate");
    }
    int Count()
    {
        int items = lens.State.StorableForSelectedStorageInView.Count;
        int overlays = component.GraphicsManager.GetAllGraphicObjects().Values.OfType<GraphicObject_ThingOverlay>().Count();
        if (!lens.IsActive || items != 1000 || overlays != items)
            throw new Exception($"Expected 1000 visible items, got {items} items and {overlays} overlays");
        return items;
    }
    await Performance.Measure(Activate, Deactivate, Count);
}
finally
{
    if (lens.IsActive) await Rwh.Keyboard.Up(KeyCode.R);
    Find.Selector.ClearSelection();
    storage.Delete(false);
}

// parents: @.frostline/graph/s-testing.xml
#load "flat_16.csx"
#load "../lib/assert.csx"

class StorageFixture(Flat world) : IDisposable
{
    public Map Map => world.Map;
    public Pawn Pawn => world.Pawn;
    public Thing Steel { get; } = RwhThings.Spawn("Steel", Cell((7, 8)));
    public Thing Wood { get; } = RwhThings.Spawn("WoodLog", Cell((9, 8)));
    public IEnumerable<Zone_Stockpile> Stockpiles => Map.zoneManager.AllZones.OfType<Zone_Stockpile>();
    readonly List<Thing> shelves = new();

    public static IntVec3 Cell((int x, int z) at) => new(at.x, 0, at.z);
    public Thing Spawn(string def, (int, int) at) => RwhThings.Spawn(def, Cell(at));

    // Set up controls through vanilla APIs, independent of the code under test.
    public Zone_Stockpile Stockpile((int, int) from, (int, int) to)
    {
        var zone = new Zone_Stockpile(StorageSettingsPreset.DefaultStockpile, Map.zoneManager);
        Map.zoneManager.RegisterZone(zone);
        foreach (var cell in CellRect.FromLimits(Cell(from), Cell(to)).Cells) zone.AddCell(cell);
        zone.settings.filter.SetDisallowAll();
        return zone;
    }

    public IStoreSettingsParent Shelf((int, int) at)
    {
        var shelf = ThingMaker.MakeThing(ThingDef.Named("ShelfSmall"), ThingDefOf.Steel);
        shelf.SetFactionDirect(Faction.OfPlayer);
        GenSpawn.Spawn(shelf, Cell(at), Map);
        shelves.Add(shelf);
        var storage = (IStoreSettingsParent)shelf;
        storage.GetStoreSettings().filter.SetDisallowAll();
        return storage;
    }

    public void Allow(IStoreSettingsParent storage, Thing item) =>
        storage.GetStoreSettings().filter.SetAllow(item.def, true);

    public bool Allows(IStoreSettingsParent storage, Thing item) =>
        storage.GetStoreSettings().filter.Allows(item.def);

    public void Dispose()
    {
        Find.Selector.ClearSelection();
        foreach (var zone in Stockpiles.ToList()) zone.Delete(false);
        foreach (var shelf in shelves) shelf.Destroy();
        if (Pawn.carryTracker.CarriedThing != null)
            Assert.True(Pawn.carryTracker.TryDropCarriedThing(Pawn.Position, ThingPlaceMode.Direct, out _));
    }
}

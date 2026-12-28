// parents: @.frostline/graph/m-storage-lens-core.xml
using Microtools.Graphics;
using Verse;

namespace Microtools.Features.StorageLens;

public class ThingsProvider(State state)
{
    public void Update()
    {
        var items = state.StorableForSelectedStorageInView;
        items.Clear();
        var map = state.CurrentMap;
        if (map == null) return;

        var filter = state.SelectedStorage?.GetParentStoreSettings()?.filter;
        foreach (var thing in ThingRenderTap.Data.Keys)
        {
            if (thing.Destroyed || thing.MapHeld != map || !thing.def.EverStorable(false)) continue;
            if (!thing.Spawned && thing.ParentHolder is not Pawn_CarryTracker) continue;
            if (filter != null && !filter.Allows(thing.def)) continue;
            if (!map.fogGrid.IsFogged(thing.PositionHeld)) items.Add(thing);
        }
    }
}

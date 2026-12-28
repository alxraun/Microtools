// parents: @.frostline/graph/s-testing.xml
using Microtools.Graphics;
using Microtools.Features.StorageLens;
using System.Reflection;

// Suppress one instance without removing it from its slot or changing the shared def.
sealed class RenderTarget
{
    sealed class Hidden : Graphic
    {
        public override void Print(SectionLayer layer, Thing thing, float extraRotation) { }
        public override void DrawWorker(Vector3 loc, Rot4 rot, ThingDef def, Thing thing, float extraRotation) { }
    }

    static readonly FieldInfo GraphicSlot = typeof(Thing).GetField("graphicInt", BindingFlags.Instance | BindingFlags.NonPublic);
    public readonly Thing Item;
    readonly Graphic original;
    readonly bool dynamicDraw;
    readonly bool section;
    bool visible = true;

    public RenderTarget(Thing item)
    {
        Item = item;
        dynamicDraw = item.Spawned && item.def.drawerType != DrawerType.MapMeshOnly;
        if (item.def.drawerType == DrawerType.None) throw new Exception($"No drawing path for {item}");
        section = item.Spawned && item.def.category != ThingCategory.Item &&
                  item.def.drawerType != DrawerType.RealtimeOnly;
        if (!section && (!item.Spawned || item.def.drawerType != DrawerType.RealtimeOnly))
        {
            original = item.Graphic;
            if (original == null || !ReferenceEquals(original, GraphicSlot.GetValue(item)))
                throw new Exception($"Cannot isolate graphic for {item}");
        }
    }

    // Plant.Print and component PostPrintOnto can bypass Graphic.Print. Rebuild just
    // the general layer while omitting the root cell entry. Never yield with a changed grid.
    public static void RefreshSection(Map map, RenderTarget[] targets)
    {
        if (!targets.Any(t => t.section)) return;
        var removed = new Stack<(List<Thing> list, int index, Thing item)>();
        try
        {
            foreach (var target in targets.Where(t => t.section && !t.visible))
            {
                var item = target.Item;
                var list = map.thingGrid.ThingsListAt(item.Position);
                int index = list.IndexOf(item);
                if (index < 0) throw new Exception($"Missing grid entry for {item}");
                list.RemoveAt(index);
                removed.Push((list, index, item));
            }
            map.mapDrawer.RegenerateLayerNow(typeof(SectionLayer_ThingsGeneral));
        }
        finally
        {
            foreach (var entry in removed) entry.list.Insert(entry.index, entry.item);
        }
    }

    public void Show(bool value)
    {
        if (visible == value) return;
        visible = value;
        if (dynamicDraw)
        {
            if (value) Item.Map.dynamicDrawManager.RegisterDrawable(Item);
            else Item.Map.dynamicDrawManager.DeRegisterDrawable(Item);
        }
        if (original != null)
        {
            GraphicSlot.SetValue(Item, value ? original : new Hidden());
            if (Item.Spawned) Item.DirtyMapMesh(Item.Map);
        }
    }
}

// Keep knowledge of the candidate's material here. Never read its geometry for the reference.
sealed class RenderProbe(Thing item) : IGraphicObject
{
    static readonly FieldInfo MaterialSlot = typeof(GraphicObject_ThingOverlay)
        .GetField("_overlayMaterial", BindingFlags.NonPublic | BindingFlags.Instance);
    readonly GraphicObject_ThingOverlay overlay = new(item);
    public object Key => this;
    public GraphicObjectState State { get; set; } = GraphicObjectState.Active;
    public Color? Tint;
    public bool Diagnostic;
    Material diagnostic;
    public void OnRegistered() { }

    public void Update()
    {
        if (!Tint.HasValue) return;
        overlay.Color = Tint.Value;
        overlay.Update();
    }

    public void Render()
    {
        if (!Tint.HasValue) return;
        if (!Diagnostic) { overlay.Render(); return; }
        var material = (Material)MaterialSlot.GetValue(overlay);
        if (material == null) return;
        if (diagnostic == null)
            diagnostic = new Material(material) { shader = ShaderDatabase.Cutout };
        try
        {
            MaterialSlot.SetValue(overlay, diagnostic);
            overlay.Render();
        }
        finally { MaterialSlot.SetValue(overlay, material); }
    }

    public void Dispose()
    {
        overlay.Dispose();
        if (diagnostic != null) UnityEngine.Object.Destroy(diagnostic);
    }
}

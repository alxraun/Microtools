// parents: @.frostline/graph/s-testing.xml
#load "flat_16.csx"
#load "../../.agents/skills/rwh/lib/RwhScreen.csx"
#load "../lib/render_probe.csx"
using Microtools;

sealed class Rendering(Flat world) : IDisposable
{
    readonly List<Thing> spawned = new();
    readonly List<RenderTarget[]> groups = new();
    readonly bool screenshotMode = Find.ScreenshotModeHandler.Active;
    readonly Vector3 camera = Find.Camera.transform.position;
    readonly float size = Find.CameraDriver.RootSize;
    readonly bool shadows = DebugViewSettings.drawShadows;
    readonly List<Func<int, int, Thing[]>> pending = new();
    int spacing = 4;
    public Map Map => world.Map;

    public static async Task<Rendering> Build()
    {
        var world = await Flat16.Build();
        RwhTime.Pause();
        var scene = new Rendering(world);
        RwhScreen.Jump(world.Center);
        Find.ScreenshotModeHandler.Active = true;
        DebugViewSettings.drawShadows = false;
        DebugViewSettings.drawShadowsToggled();
        return scene;
    }

    public Thing Track(Thing thing)
    {
        spawned.Add(thing);
        return thing;
    }

    public Thing Spawn(string name, int x, int z, int count = 1, string stuff = null, Rot4? rotation = null)
    {
        var cell = new IntVec3(x, 0, z);
        var thing = Track(RwhThings.Spawn(name, cell, count, stuff, rotation));
        if (!thing.Spawned || thing.Position != cell) throw new Exception($"Failed to place {name} at {cell}");
        return thing;
    }

    public Pawn SpawnPawn(int x = 8, int z = 8, string kind = "Colonist")
    {
        if (kind == "Colonist") return (Pawn)Track(world.SpawnPawn((x, z)));
        var pawn = PawnGenerator.GeneratePawn(PawnKindDef.Named(kind));
        return (Pawn)Track(GenSpawn.Spawn(pawn, new IntVec3(x, 0, z), Map));
    }

    public void AddPawn(string kind, Rot4? facing = null) => AddGroup((x, z) =>
    {
        var pawn = SpawnPawn(x, z, kind);
        pawn.Rotation = facing ?? Rot4.South;
        return new Thing[] { pawn };
    }, 6);

    public void Add(string name, int count = 1, string stuff = null, Rot4? rotation = null)
    {
        var def = ThingDef.Named(name);
        var draw = def.graphicData?.drawSize ?? Vector2.one;
        float extent = Math.Max(Math.Max(draw.x, draw.y), Math.Max(def.Size.x, def.Size.z));
        // Plant.Print offsets a tall crown above the root cell.
        if (def.plant != null)
            extent = Math.Max(extent, def.plant.visualSizeRange.max * (1f + draw.x) - 1f);
        AddGroup((x, z) =>
        {
            var thing = Spawn(name, x, z, count, stuff, rotation);
            if (thing is Plant plant) plant.Growth = 1f;
            return new[] { thing };
        }, Mathf.CeilToInt(extent) + 2);
    }

    public void AddGroup(Func<int, int, Thing[]> create, int pitch = 4)
    {
        if (pitch > 14) throw new Exception("Object needs a larger test map");
        spacing = Math.Max(spacing, pitch);
        pending.Add(create);
    }

    // One group per screen region. Corresponding slots across groups share frames.
    public void Group(params Thing[] items)
    {
        if (items.Length == 0 || groups.Any(g => g.Length != items.Length))
            throw new Exception("Expected equal, nonempty groups");
        var cell = items[0].PositionHeld;
        if (items.Any(t => t.PositionHeld != cell) || groups.Any(g =>
            Math.Abs(g[0].Item.PositionHeld.x - cell.x) < spacing &&
            Math.Abs(g[0].Item.PositionHeld.z - cell.z) < spacing))
            throw new Exception("Use one cell per group and leave space between groups");
        groups.Add(items.Select(t => new RenderTarget(t)).ToArray());
    }

    public async Task Measure(params int[] zooms)
    {
        if (zooms.Length == 0) zooms = new[] { 11, 15, 20, 25 };
        if (pending.Count == 0)
        {
            if (groups.Count == 0) throw new Exception("No render targets");
            await Capture(zooms);
            return;
        }
        if (groups.Count != 0) throw new Exception("Use automatic or explicit placement per scene");
        int side = Map.Size.x / spacing;
        foreach (var batch in pending.Chunk(side * side))
        {
            int columns = Math.Min(side, Mathf.CeilToInt(Mathf.Sqrt(batch.Length)));
            int rows = (batch.Length + columns - 1) / columns;
            for (int i = 0; i < batch.Length; i++)
            {
                int x = world.Center.x + i % columns * spacing - (columns - 1) * spacing / 2;
                int z = world.Center.z + i / columns * spacing - (rows - 1) * spacing / 2;
                Group(batch[i](x, z));
            }
            await Capture(zooms);
            ClearBatch();
        }
    }

    async Task Capture(int[] zooms)
    {
        // Spawn dust can outlive a fixed delay. The flat test world owns these effects.
        foreach (var system in world.Map.flecks.Systems) system.RemoveAllFlecks(_ => true);
        // RimWorld draws Thing labels even in screenshot mode. No spawning during capture.
        var labels = world.Map.listerThings.ThingsInGroup(ThingRequestGroup.HasGUIOverlay);
        var savedLabels = labels.ToArray();
        var manager = world.Map.GetMicrotoolsMapComponent().GraphicsManager;
        var targets = groups.SelectMany(g => g).ToArray();
        IDisposable session = null;
        var probes = new List<RenderProbe>();
        foreach (var target in targets)
        {
            var t = target.Item;
            Console.WriteLine($"TARGET {t.ThingID} {t.def.category} cell={t.PositionHeld} count={t.stackCount} rotation={t.Rotation} stuff={t.Stuff?.defName}");
        }
        int slots = groups.First().Length;
        bool paved = slots == 1 && targets.All(t => t.Item.def.category == ThingCategory.Item);
        int reach = targets.Max(t => Math.Max(Math.Abs(t.Item.PositionHeld.x - world.Center.x),
                                              Math.Abs(t.Item.PositionHeld.z - world.Center.z)));
        string id = Guid.NewGuid().ToString("N")[..10];
        try
        {
            labels.Clear();
            foreach (var zoom in zooms)
            {
                Find.CameraDriver.SetRootSize(zoom);
                await Rwh.WaitFrames(20);
                float pixels = Find.CameraDriver.CellSizePixels;
                int radius = Mathf.CeilToInt((spacing / 2f - 0.25f) * pixels);
                var center = world.Center.ToVector3Shifted().MapToUIPosition() * Prefs.UIScale;
                var (width, height) = Rwh.Screen.Resolution;
                int half = radius + Mathf.CeilToInt(reach * pixels) + 4;
                if (center.x < half || center.y < half || center.x + half > width || center.y + half > height)
                    throw new Exception($"Capture does not fit {width}x{height} at zoom {zoom}");
                string prefix = $"{id}-{zoom}";
                async Task Shot(string name)
                {
                    await Rwh.WaitFrames(5);
                    await RwhScreen.Shot(world.Center, new IntVec2(2 * half, 2 * half), $"{prefix}-{name}.png");
                }
                void Show(Func<int, bool> visible)
                {
                    for (int i = 0; i < targets.Length; i++) targets[i].Show(visible(i % slots));
                    RenderTarget.RefreshSection(Map, targets);
                }
                void Paint(int slot, Color? color, bool all = false)
                {
                    for (int i = 0; i < probes.Count; i++)
                    {
                        probes[i].Diagnostic = !all;
                        probes[i].Tint = i % slots == slot ? color : all ? Color.green : null;
                    }
                }

                // Resolve lazy graphic variants before comparing regenerated sections.
                RenderTarget.RefreshSection(Map, targets);
                if (session == null)
                {
                    await Shot("untapped");
                    session = Microtools.Graphics.ThingRenderTap.Acquire();
                }
                await Shot("full");
                // The first vanilla draw initializes the pawn render tree for corpses.
                if (probes.Count == 0)
                {
                    foreach (var target in targets)
                    {
                        var probe = new RenderProbe(target.Item);
                        probes.Add(probe);
                        manager.RegisterGraphicObject(probe);
                    }
                }
                Show(_ => false);
                await Shot("empty");
                if (slots == 1) Show(_ => true);
                for (int slot = 0; slot < slots; slot++)
                {
                    if (slots > 1)
                    {
                        Show(i => i == slot);
                        await Shot($"solo{slot}");
                    }
                    Paint(slot, Color.black);
                    await Shot($"black{slot}");
                    Paint(slot, Color.white);
                    await Shot($"white{slot}");
                    Paint(slot, null);
                    if (slots > 1)
                    {
                        Show(i => i != slot);
                        await Shot($"without{slot}");
                        Show(_ => true);
                        Paint(slot, null, true);
                        await Shot($"off{slot}");
                    }
                    Paint(slot, Color.red, true);
                    await Shot($"red{slot}");
                    Paint(slot, Color.green, true);
                    await Shot($"green{slot}");
                    Paint(slot, null);
                    foreach (var group in groups)
                    {
                        var item = group[slot].Item;
                        var point = item.PositionHeld.ToVector3Shifted().MapToUIPosition() * Prefs.UIScale;
                        int x = half + (int)point.x - (int)center.x, y = half + (int)point.y - (int)center.y;
                        Console.WriteLine($"PIXELS {prefix} {slot} {slots} {x} {y} {radius} {item.ThingID} {item.def.drawerType} {paved}");
                    }
                }
                await Shot("restored");
                // Paving removes terrain scatter permanently. Capture every soil frame first.
                if (paved)
                {
                    foreach (var cell in Map.AllCells) Map.terrainGrid.SetTerrain(cell, TerrainDefOf.Concrete);
                    await Shot("pavedFull");
                    Show(_ => false);
                    await Shot("pavedEmpty");
                    Show(_ => true);
                    foreach (var cell in Map.AllCells) Map.terrainGrid.SetTerrain(cell, TerrainDefOf.Soil);
                }
            }
        }
        finally
        {
            session?.Dispose();
            labels.AddRange(savedLabels);
            foreach (var target in targets) target.Show(true);
            RenderTarget.RefreshSection(Map, targets);
            foreach (var cell in world.Map.AllCells)
                if (paved && world.Map.terrainGrid.TerrainAt(cell) == TerrainDefOf.Concrete)
                    world.Map.terrainGrid.SetTerrain(cell, TerrainDefOf.Soil);
            foreach (var probe in probes) manager.UnregisterGraphicObject(probe);
            await Rwh.WaitFrames(3);
        }
    }

    void ClearBatch()
    {
        foreach (var thing in spawned.AsEnumerable().Reverse())
            if (!thing.Destroyed) thing.Destroy();
        spawned.Clear();
        groups.Clear();
    }

    public void Dispose()
    {
        try { ClearBatch(); }
        finally
        {
            Find.ScreenshotModeHandler.Active = screenshotMode;
            Find.CameraDriver.SetRootPosAndSize(camera, size);
            DebugViewSettings.drawShadows = shadows;
            DebugViewSettings.drawShadowsToggled();
        }
    }
}

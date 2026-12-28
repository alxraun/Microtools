// parents: @.frostline/graph/m-render-tap.xml
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using HarmonyLib;
using UnityEngine;
using Verse;
using Verse.Profile;

namespace Microtools.Graphics;

public readonly record struct RenderPart(
    Mesh Mesh, Matrix4x4 Matrix, Material Material, int Layer, int SubmeshIndex,
    MaterialPropertyBlock Properties, int RenderQueue
);

public sealed class ThingRenderData
{
    internal readonly List<RenderPart> Buffer = [];
    internal int StaticCount;
    // Pooled entries can be republished for a different owner or mesh.
    internal long Generation;
    public IReadOnlyList<RenderPart> Parts { get; }
    internal ThingRenderData() => Parts = Buffer.AsReadOnly();
}

/// <summary>Borrowed map draws. Read after map rendering, never retain or mutate across frames.</summary>
public static class ThingRenderTap
{
    internal const string Category = "Microtools.RenderTap";
    internal static void Install() =>
        new Harmony("Alx." + Category).PatchCategory(typeof(ThingRenderTap).Assembly, Category);

    internal static bool Active => Clients.Count != 0;
    private static readonly List<Thing> DynamicOwners = [];
    private static readonly Dictionary<Thing, ThingRenderData> Entries = [];
    private static readonly ReadOnlyDictionary<Thing, ThingRenderData> View = new(Entries);
    private static readonly Stack<ThingRenderData> Pool = [];
    private static readonly HashSet<Lease> Clients = [];
    private static Map map;
    private static int frame = -1;

    internal static bool CurrentFrame => frame == Time.frameCount && map == Find.CurrentMap;

    public static IReadOnlyDictionary<Thing, ThingRenderData> Data
    {
        get
        {
            if (Active && !CurrentFrame)
                ResetEntries();
            return View;
        }
    }

    /// <summary>Acquire on the game thread outside map drawing. Data arrives on the next map draw.</summary>
    public static IDisposable Acquire()
    {
        var client = new Lease();
        Clients.Add(client);
        return client;
    }

    private sealed class Lease : IDisposable
    {
        public void Dispose()
        {
            if (Clients.Remove(this) && Clients.Count == 0) Shutdown();
        }
    }

    // Static parts are a stable prefix. Only owners with a dynamic tail need a visit.
    private static void ClearDynamic()
    {
        foreach (var owner in DynamicOwners)
        {
            var entry = Entries[owner];
            entry.Buffer.RemoveRange(entry.StaticCount, entry.Buffer.Count - entry.StaticCount);
            if (entry.StaticCount != 0) continue;
            Entries.Remove(owner);
            Pool.Push(entry);
        }
        DynamicOwners.Clear();
    }

    internal static void ResetEntries()
    {
        StaticCapture.Invalidate();
        DynamicOwners.Clear();
        foreach (var entry in Entries.Values)
        {
            entry.Generation++;
            entry.StaticCount = 0;
            entry.Buffer.Clear();
            Pool.Push(entry);
        }
        Entries.Clear();
    }

    private static void Shutdown()
    {
        Clients.Clear();
        ResetEntries();
        Pool.Clear();
        StaticCapture.Clear();
        map = null;
        frame = -1;
    }

    internal static void Add(Thing owner, RenderPart part, bool isStatic = false)
    {
        if (frame != Time.frameCount || owner.MapHeld != map || map == null) return;
        if (!Entries.TryGetValue(owner, out var entry))
        {
            entry = Pool.TryPop(out var pooled) ? pooled : new ThingRenderData();
            Entries.Add(owner, entry);
        }
        if (isStatic) entry.StaticCount++;
        else if (entry.Buffer.Count == entry.StaticCount) DynamicOwners.Add(owner);
        entry.Buffer.Add(part);
    }

    [HarmonyPatchCategory(Category)]
    [HarmonyPatch(typeof(MapDrawer), nameof(MapDrawer.DrawMapMesh))]
    private static class BeginFrame
    {
        private static void Prefix()
        {
            if (!Active) return;
            if (map != Find.CurrentMap)
            {
                ResetEntries();
                StaticCapture.Clear();
            }
            else ClearDynamic();
            map = Find.CurrentMap;
            frame = Time.frameCount;
            StaticCapture.Begin();
        }

        private static void Postfix()
        {
            if (Active) StaticCapture.Publish();
        }
    }

    [HarmonyPatchCategory(Category)]
    [HarmonyPatch(typeof(MemoryUtility), nameof(MemoryUtility.ClearAllMapsAndWorld))]
    private static class Unload
    {
        private static void Prefix() => Shutdown();
    }
}

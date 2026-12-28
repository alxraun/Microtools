// parents: @.frostline/graph/m-render-tap.xml
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using Verse;

namespace Microtools.Graphics;

internal static class StaticCapture
{
    private static readonly Dictionary<SectionLayer_ThingsGeneral, SectionData> Sections = [];
    private static readonly List<SectionData> Visible = [];
    private static int drawn;
    private static bool dirty = true;
    private static CellRect view;

    private sealed class SectionData
    {
        internal readonly List<Slice> Slices = [];
        private readonly Dictionary<LayerSubMesh, bool> _enabled = [];

        internal void Track(LayerSubMesh source) => _enabled.TryAdd(source, false);

        // Vanilla can temporarily disable a submesh only for the duration of DrawLayer.
        internal void Observe()
        {
            foreach (var pair in _enabled)
            {
                bool enabled = pair.Key.finalized && !pair.Key.disabled;
                if (enabled == pair.Value) continue;
                _enabled[pair.Key] = enabled;
                dirty = true;
            }
        }

        internal bool Enabled(LayerSubMesh source) => _enabled[source];

        internal void Release()
        {
            foreach (var slice in Slices) slice.Release();
            Slices.Clear();
            _enabled.Clear();
            dirty = true;
        }
    }

    internal static void Invalidate() => dirty = true;

    internal static void Begin()
    {
        drawn = 0;
        var next = Find.CameraDriver.CurrentViewRect.ExpandedBy(1);
        if (next != view) dirty = true;
        view = next;
    }

    internal static void Publish()
    {
        if (drawn < Visible.Count)
        {
            Visible.RemoveRange(drawn, Visible.Count - drawn);
            dirty = true;
        }
        if (!dirty) return;
        ThingRenderTap.ResetEntries();
        foreach (var section in Visible)
            foreach (var slice in section.Slices)
                slice.Publish(section);
        dirty = false;
    }

    private sealed class Slice(Thing owner, LayerSubMesh source, int start, int count, int[] indices)
    {
        private Mesh mesh;
        private SharedQuad shared;
        private Matrix4x4 matrix = Matrix4x4.identity;

        private bool TryShare()
        {
            if (count != 4) return false;
            var origin = owner.Position.ToVector3Shifted();
            origin.y = 0f;
            shared = SharedQuad.Acquire(source, start, indices, origin);
            if (shared == null) return false;
            mesh = shared.Mesh;
            matrix = Matrix4x4.Translate(origin);
            return true;
        }

        public void Publish(SectionData section)
        {
            if (!owner.Spawned || !view.Contains(owner.Position) || !section.Enabled(source))
                return;
            if (mesh == null && !TryShare())
            {
                mesh = new Mesh();
                mesh.SetVertices(source.verts.GetRange(start, count));
                mesh.SetTriangles(indices, 0);
                if (source.uvs.Count >= start + count) mesh.SetUVs(0, source.uvs.GetRange(start, count));
                if (source.uvsChannelTwo.Count >= start + count) mesh.SetUVs(1, source.uvsChannelTwo.GetRange(start, count));
                if (source.colors.Count >= start + count) mesh.SetColors(source.colors.GetRange(start, count));
                if (source.normals.Count >= start + count) mesh.SetNormals(source.normals.GetRange(start, count));
            }
            ThingRenderTap.Add(owner, new(mesh, matrix, source.material, source.renderLayer, 0, null, 0), isStatic: true);
        }

        public void Release()
        {
            if (shared != null) shared.Release();
            else if (mesh != null) Object.Destroy(mesh);
        }
    }

    internal static void Clear()
    {
        foreach (var section in Sections.Values) section.Release();
        Visible.Clear();
        drawn = 0;
        Sections.Clear();
    }

    [HarmonyPatchCategory(ThingRenderTap.Category)]
    [HarmonyPatch(typeof(SectionLayer_Things), nameof(SectionLayer_Things.Regenerate))]
    private static class Rebuild
    {
        private static void Prefix(SectionLayer_Things __instance)
        {
            if (ThingRenderTap.Active && __instance is SectionLayer_ThingsGeneral layer
                && Sections.TryGetValue(layer, out var section))
                section.Release();
        }
    }

    [HarmonyPatchCategory(ThingRenderTap.Category)]
    [HarmonyPatch(typeof(SectionLayer_ThingsGeneral), "TakePrintFrom")]
    private static class Print
    {
        // Keep nested layer rebuilds independent without allocating a list per printed Thing.
        private static readonly Stack<List<int>> Pool = [];

        private static void Prefix(SectionLayer_ThingsGeneral __instance, out List<int> __state)
        {
            __state = null;
            if (!ThingRenderTap.Active || !Sections.ContainsKey(__instance)) return;
            __state = Pool.TryPop(out var list) ? list : [];
            foreach (var source in __instance.subMeshes) __state.Add(source.tris.Count);
        }

        private static void Postfix(SectionLayer_ThingsGeneral __instance, Thing t, List<int> __state)
        {
            if (__state == null || !Sections.TryGetValue(__instance, out var section)) return;
            for (int i = 0; i < __instance.subMeshes.Count; i++)
            {
                var source = __instance.subMeshes[i];
                int first = i < __state.Count ? __state[i] : 0;
                int length = source.tris.Count - first;
                if (length <= 0) continue;
                var indices = new int[length];
                source.tris.CopyTo(first, indices, 0, length);
                int min = int.MaxValue, max = -1;
                foreach (int index in indices)
                {
                    min = System.Math.Min(min, index);
                    max = System.Math.Max(max, index);
                }
                if (min < 0 || max >= source.verts.Count) continue;
                for (int j = 0; j < length; j++) indices[j] -= min;
                section.Track(source);
                section.Slices.Add(new(t, source, min, max - min + 1, indices));
            }
            __state.Clear();
            Pool.Push(__state);
        }
    }

    [HarmonyPatchCategory(ThingRenderTap.Category)]
    [HarmonyPatch(typeof(MapDrawLayer), nameof(MapDrawLayer.DrawLayer))]
    private static class Draw
    {
        private static void Prefix(MapDrawLayer __instance)
        {
            if (!ThingRenderTap.Active || __instance is not SectionLayer_ThingsGeneral layer || !layer.Visible) return;
            // Sections built before acquisition lack per-Thing boundaries.
            if (!Sections.TryGetValue(layer, out var section))
            {
                Sections.Add(layer, section = new SectionData());
                try
                {
                    layer.Regenerate();
                    layer.RefreshSubMeshBounds();
                }
                catch (System.Exception ex)
                {
                    section.Release();
                    Sections.Remove(layer);
                    Log.Error("renderTap.sectionFailed", ("exception", ex));
                    return;
                }
            }
            section.Observe();
            if (drawn == Visible.Count)
            {
                Visible.Add(section);
                dirty = true;
            }
            else if (Visible[drawn] != section)
            {
                Visible[drawn] = section;
                dirty = true;
            }
            drawn++;
        }
    }
}

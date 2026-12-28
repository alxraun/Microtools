// parents: @.frostline/graph/m-render-tap.xml
using System.Collections.Generic;
using UnityEngine;
using Verse;

namespace Microtools.Graphics;

// Only share plain quads with identical vertex channels and topology after translation.
// Materials, render layers and world transforms remain per draw.
internal sealed class SharedQuad
{
    private readonly record struct Vertex(Vector3 Position, Vector3 Uv, Color32 Color);
    private readonly record struct Key(Vertex A, Vertex B, Vertex C, Vertex D, int Indices);
    private static readonly Dictionary<Key, SharedQuad> Cache = [];
    private readonly Key _key;
    private int _references;
    internal readonly Mesh Mesh = new();

    private SharedQuad(Key key, int[] indices)
    {
        _key = key;
        Mesh.SetVertices(new List<Vector3> { key.A.Position, key.B.Position, key.C.Position, key.D.Position });
        Mesh.SetTriangles(indices, 0);
        Mesh.SetUVs(0, new List<Vector3> { key.A.Uv, key.B.Uv, key.C.Uv, key.D.Uv });
        Mesh.SetColors(new List<Color32> { key.A.Color, key.B.Color, key.C.Color, key.D.Color });
    }

    internal static SharedQuad Acquire(LayerSubMesh source, int start, int[] indices, Vector3 origin)
    {
        if (indices.Length != 6 || source.uvs.Count < start + 4 || source.colors.Count < start + 4
            || source.normals.Count != 0 || source.uvsChannelTwo.Count != 0)
            return null;

        // Four vertices, so each rebased index fits exactly in two bits.
        int bits = 0;
        foreach (int index in indices) bits = (bits << 2) | index;
        Vertex Read(int i) => new(source.verts[i] - origin, source.uvs[i], source.colors[i]);
        var key = new Key(Read(start), Read(start + 1), Read(start + 2), Read(start + 3), bits);
        if (!Cache.TryGetValue(key, out var quad))
        {
            quad = new SharedQuad(key, indices);
            Cache.Add(key, quad);
        }
        quad._references++;
        return quad;
    }

    internal void Release()
    {
        if (--_references != 0) return;
        Cache.Remove(_key);
        Object.Destroy(Mesh);
    }
}

// parents: @.frostline/graph/m-render-tap.xml
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Verse;

namespace Microtools.Graphics;

/// <summary>
/// Draws captured parts while the caller holds a ThingRenderTap lease.
/// The callback receives a writable property block and the original part colour.
/// The block is valid only during the callback.
/// </summary>
public sealed class ThingOverlayRenderer(Action<MaterialPropertyBlock, Color> configure) : IDisposable
{
    private static readonly int ColorId = Shader.PropertyToID("_Color");
    private readonly Dictionary<(Material, Shader), Material> _materials = [];
    private readonly MaterialPropertyBlock _scratch = new();
    private Material _source;
    private Shader _shader;
    private Material _material;
    private Color _original;
    private int? _revision;
    private bool _disposed;

    private Thing _target;
    private ThingRenderData _entry;
    private long _generation;
    private float _offset;
    private RenderPart _command;

    /// <param name="effectRevision">Opt in to reuse for static parts. Change this value
    /// whenever an input to configure changes. Omit it for an arbitrary callback.</param>
    public void Draw(Thing thing, Shader shader, float altitudeOffset = Altitudes.AltInc,
        int? effectRevision = null)
    {
        if (_disposed || shader == null) return;

        // A static entry may gain dynamic parts without a new static publication.
        if (_entry != null && ReferenceEquals(_target, thing) && ReferenceEquals(_shader, shader)
            && _offset == altitudeOffset && effectRevision == _revision
            && _entry.Generation == _generation && _entry.Buffer.Count == 1
            && ThingRenderTap.CurrentFrame && _source.GetColor(ColorId).Equals(_original))
        {
            Submit(in _command, _scratch);
            return;
        }

        _entry = null;
        if (!ThingRenderTap.Data.TryGetValue(thing, out var data))
            return;

        for (int i = 0; i < data.Parts.Count; i++)
        {
            var part = data.Parts[i];
            if (part.Material == MatBases.SunShadowFade) continue;

            if (!ReferenceEquals(_source, part.Material) || !ReferenceEquals(_shader, shader))
            {
                var key = (part.Material, shader);
                if (!_materials.TryGetValue(key, out _material))
                {
                    _material = new Material(part.Material) { shader = shader };
                    _materials.Add(key, _material);
                }
                _source = part.Material;
                _shader = shader;
                _revision = null;
            }

            var properties = _scratch;
            if (part.Properties != null)
            {
                properties = part.Properties.Clone();
                configure(properties, properties.HasColor(ColorId)
                    ? properties.GetColor(ColorId) : _source.GetColor(ColorId));
            }
            else
            {
                var original = _source.GetColor(ColorId);
                var revision = i < data.StaticCount ? effectRevision : null;
                if (!revision.HasValue || revision != _revision || !original.Equals(_original))
                {
                    _revision = null;
                    properties.Clear();
                    configure(properties, original);
                    _original = original;
                    _revision = revision;
                }
            }

            var matrix = part.Matrix;
            matrix.m13 += altitudeOffset;
            var command = part with { Matrix = matrix };
            if (data.StaticCount == 1 && data.Parts.Count == 1 && part.Properties == null
                && _revision.HasValue)
            {
                _target = thing;
                _entry = data;
                _generation = data.Generation;
                _offset = altitudeOffset;
                _command = command;
            }
            Submit(in command, properties);
        }
    }

    private void Submit(in RenderPart command, MaterialPropertyBlock properties) =>
        UnityEngine.Graphics.DrawMesh(
            command.Mesh, command.Matrix, _material, command.Layer, null, command.SubmeshIndex,
            properties, ShadowCastingMode.On, true, command.RenderQueue
        );

    public void Dispose()
    {
        _disposed = true;
        _entry = null;
        _target = null;
        _command = default;
        foreach (var material in _materials.Values) UnityEngine.Object.Destroy(material);
        _materials.Clear();
    }
}

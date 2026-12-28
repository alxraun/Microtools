// parents: @.frostline/graph/m-storage-lens-overlays.xml
using System;
using Microtools.Graphics;
using UnityEngine;
using Verse;

namespace Microtools.Features.StorageLens;

public sealed class GraphicObject_ThingOverlay : IGraphicObject, IHasColor, IHasAlpha
{
    private readonly Thing _targetThing;
    private readonly ThingOverlayRenderer _renderer;
    private static readonly int Tint = Shader.PropertyToID("_Color");
    private static readonly int Blend = Shader.PropertyToID("_EffectBlendFactor");
    private static readonly int Original = Shader.PropertyToID("_OriginalBaseColor");
    private static readonly int Saturation = Shader.PropertyToID("_SaturationBlendFactor");
    private static readonly int Brightness = Shader.PropertyToID("_BrightnessBlendFactor");
    private static readonly int Cutoff = Shader.PropertyToID("_Cutoff");
    private IDisposable _session;
    private int _effectRevision;

    public GraphicObject_ThingOverlay(Thing targetThing)
    {
        _targetThing = targetThing;
        _renderer = new ThingOverlayRenderer(Configure);
    }

    public GraphicObjectState State { get; set; }
    public Color Color
    {
        get;
        set
        {
            if (field.Equals(value)) return;
            field = value;
            _effectRevision++;
        }
    } = Color.white;

    public float Alpha
    {
        get;
        set
        {
            if (field == value) return;
            field = value;
            _effectRevision++;
        }
    } = 1f;

    public object Key => (_targetThing, typeof(GraphicObject_ThingOverlay));

    // The manager keeps rendering a fading overlay after the lens releases its own lease.
    public void OnRegistered() => _session ??= ThingRenderTap.Acquire();

    public void Update()
    {
        if (_targetThing.Destroyed || !_targetThing.SpawnedOrAnyParentSpawned)
            State = GraphicObjectState.PendingRemoval;
    }

    public void Render() =>
        _renderer.Draw(_targetThing, ShaderManager.HSVColorizeCutoutShader, effectRevision: _effectRevision);

    private void Configure(MaterialPropertyBlock properties, Color original)
    {
        properties.SetColor(Original, original);
        properties.SetColor(Tint, Color);
        properties.SetFloat(Blend, Alpha);
        properties.SetFloat(Saturation, 0.5f);
        properties.SetFloat(Brightness, 0f);
        properties.SetFloat(Cutoff, 0.5f);
    }

    public void Dispose()
    {
        _renderer.Dispose();
        _session?.Dispose();
        _session = null;
    }
}

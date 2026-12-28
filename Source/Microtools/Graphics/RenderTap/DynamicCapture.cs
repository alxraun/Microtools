// parents: @.frostline/graph/m-render-tap.xml
using System;
using HarmonyLib;
using UnityEngine;
using Verse;

namespace Microtools.Graphics;

internal static class DynamicCapture
{
    [ThreadStatic] private static Thing owner;

    [HarmonyPatchCategory(ThingRenderTap.Category)]
    [HarmonyPatch(typeof(Thing), nameof(Thing.DynamicDrawPhase))]
    private static class Draw
    {
        private static void Prefix(Thing __instance, DrawPhase phase, out Thing __state)
        {
            __state = owner;
            if (phase == DrawPhase.Draw && ThingRenderTap.Active) owner = __instance;
        }
        private static void Finalizer(Thing __state) => owner = __state;
    }

    [HarmonyPatchCategory(ThingRenderTap.Category)]
    [HarmonyPatch(typeof(PawnRenderUtility), nameof(PawnRenderUtility.DrawEquipmentAiming))]
    private static class Equipment
    {
        private static void Prefix(Thing eq, out Thing __state)
        {
            __state = owner;
            if (owner != null) owner = eq;
        }
        private static void Finalizer(Thing __state) => owner = __state;
    }

    [HarmonyPatchCategory(ThingRenderTap.Category)]
    [HarmonyPatch(typeof(PawnRenderUtility), nameof(PawnRenderUtility.DrawCarriedThing))]
    private static class Carry
    {
        private static void Prefix(Thing carriedThing, out Thing __state)
        {
            __state = owner;
            if (owner != null) owner = carriedThing;
        }
        private static void Finalizer(Thing __state) => owner = __state;
    }

    [HarmonyPatchCategory(ThingRenderTap.Category)]
    [HarmonyPatch(typeof(UnityEngine.Graphics), "DrawMeshCore")]
    private static class Submit
    {
        private static void Postfix(Mesh mesh, Matrix4x4 matrix, Material material, int layer,
            int submeshIndex, MaterialPropertyBlock properties, int renderQueue)
        {
            if (owner != null && ThingRenderTap.Active && mesh != null && material != null)
                ThingRenderTap.Add(owner, new(mesh, matrix, material, layer, submeshIndex, properties?.Clone(), renderQueue));
        }
    }
}

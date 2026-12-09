using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace InterventionWars.DebugTools
{
    /// <summary>Estado global de visualización de radios de sigilo y conos de visión.</summary>
    public static class DebugVisuals
    {
        public static bool ShowRanges { get; private set; }
        public static event Action<bool> Changed;

        public static void SetShowRanges(bool value)
        {
            if (ShowRanges == value) return;
            ShowRanges = value;
            Debug.Log($"[DebugVisuals] Radios/conos visibles: {value}");
            Changed?.Invoke(value);
        }

        public static Material CreateTransparentMaterial(Color color)
        {
            var shader = Shader.Find("Universal Render Pipeline/Unlit");
            if (!shader) shader = Shader.Find("Sprites/Default");
            var mat = new Material(shader);
            if (mat.HasProperty("_Surface"))
            {
                mat.SetFloat("_Surface", 1f);
                mat.SetFloat("_Blend", 0f);
                mat.SetOverrideTag("RenderType", "Transparent");
                mat.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
                mat.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
                mat.SetInt("_ZWrite", 0);
                mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                mat.renderQueue = (int)RenderQueue.Transparent;
            }
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", color);
            mat.color = color;
            return mat;
        }
    }
}

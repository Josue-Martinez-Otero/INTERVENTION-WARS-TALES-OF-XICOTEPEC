using System.Collections.Generic;
using System.Text;
using InterventionWars.Units;
using UnityEngine;

namespace InterventionWars.EditorTools
{
    /// <summary>
    /// Sonda de solo lectura para la escena abierta: alturas reales del terreno, capas del alphamap,
    /// cobertura pintada de la trocha y marcadores tacticos. No modifica nada.
    /// </summary>
    public static class AuraTrailSurvey
    {
        public static void Execute()
        {
            var sb = new StringBuilder();
            Terrain terrain = Terrain.activeTerrain;
            if (!terrain || !terrain.terrainData)
            {
                Debug.Log("[Survey] sin Terrain activo");
                return;
            }

            TerrainData data = terrain.terrainData;
            sb.AppendLine($"[Survey] escena={terrain.gameObject.scene.name} terrain={terrain.name}");
            sb.AppendLine($"[Survey] pos={terrain.transform.position} size={data.size} hmRes={data.heightmapResolution} alphaRes={data.alphamapResolution}");

            int res = data.heightmapResolution;
            float[,] h = data.GetHeights(0, 0, res, res);
            float min = float.MaxValue, max = float.MinValue;
            for (int y = 0; y < res; y++)
                for (int x = 0; x < res; x++)
                {
                    float v = h[y, x];
                    if (v < min) min = v;
                    if (v > max) max = v;
                }
            float worldMin = terrain.transform.position.y + min * data.size.y;
            float worldMax = terrain.transform.position.y + max * data.size.y;
            sb.AppendLine($"[Survey] worldY min={worldMin:F1} max={worldMax:F1}");

            sb.AppendLine($"[Survey] capas ({data.terrainLayers.Length}):");
            for (int i = 0; i < data.terrainLayers.Length; i++)
                sb.AppendLine($"    [{i}] {(data.terrainLayers[i] ? data.terrainLayers[i].name : "<null>")}");

            int alphaRes = data.alphamapResolution;
            int layers = data.terrainLayers.Length;
            float[,,] alpha = data.GetAlphamaps(0, 0, alphaRes, alphaRes);
            Vector3 origin = terrain.transform.position;
            Vector3 size = data.size;

            for (int l = 0; l < layers; l++)
            {
                int strong = 0;
                float bx0 = float.MaxValue, bx1 = float.MinValue, bz0 = float.MaxValue, bz1 = float.MinValue;
                for (int y = 0; y < alphaRes; y++)
                    for (int x = 0; x < alphaRes; x++)
                    {
                        if (alpha[y, x, l] <= 0.5f) continue;
                        strong++;
                        float wx = origin.x + (x / (float)(alphaRes - 1)) * size.x;
                        float wz = origin.z + (y / (float)(alphaRes - 1)) * size.z;
                        if (wx < bx0) bx0 = wx;
                        if (wx > bx1) bx1 = wx;
                        if (wz < bz0) bz0 = wz;
                        if (wz > bz1) bz1 = wz;
                    }
                string box = strong > 0 ? $" bbox X {bx0:F0}..{bx1:F0} Z {bz0:F0}..{bz1:F0}" : "";
                sb.AppendLine($"[Survey] capa[{l}] texeles>0.5={strong}{box}");
            }

            sb.AppendLine("[Survey] marcadores TP_:");
            foreach (var t in Object.FindObjectsByType<Transform>(FindObjectsSortMode.None))
                if (t.name.StartsWith("TP_"))
                    sb.AppendLine($"    {t.name} = {t.position}");

            sb.AppendLine("[Survey] enemigos en escena:");
            foreach (var e in Object.FindObjectsByType<UnitStats>(FindObjectsSortMode.None))
            {
                if (e.Definition == null || e.Definition.faction != Faction.Ascended) continue;
                sb.AppendLine($"    {e.name} en {e.transform.position} tipo={e.Definition.unitName}");
            }

            Debug.Log(sb.ToString());
        }
    }
}

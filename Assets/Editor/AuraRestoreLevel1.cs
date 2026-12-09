using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace InterventionWars.EditorTools
{
    /// <summary>
    /// Devuelve el heightmap del Nivel 1 al DEM original de Pahuatlán.
    /// El tallador de trochas se ejecutó varias veces sobre el mismo terreno ya modificado,
    /// así que antes de la pasada definitiva se restaura la superficie real y se reasientan
    /// los árboles sobre ella. No toca tamaño, capas ni prototipos.
    /// </summary>
    public static class AuraRestoreLevel1
    {
        private const string ScenePath = "Assets/Scenes/Level1_FogForest.unity";
        private const string RawName = "Level1_Pahuatlan_1025.raw";

        private const int RawRes = 1025;
        private const int GridX = 50, GridY = 23;   // rejilla real de muestras del DEM
        private const int Res = 513;

        public static void Execute()
        {
            var log = new StringBuilder();
            var scene = EditorSceneManager.OpenScene(ScenePath);

            var terrain = Terrain.activeTerrain;
            if (!terrain) { Debug.Log("[RESTORE] sin Terrain"); return; }
            var data = terrain.terrainData;

            string rawPath = Path.Combine(Path.GetDirectoryName(Application.dataPath), "Heightmaps", RawName);
            if (!File.Exists(rawPath)) { Debug.Log("[RESTORE] falta " + rawPath); return; }

            var bytes = File.ReadAllBytes(rawPath);
            if (bytes.Length != RawRes * RawRes * 2) { Debug.Log("[RESTORE] tamaño inesperado " + bytes.Length); return; }

            var raw = new ushort[RawRes * RawRes];
            for (int i = 0; i < raw.Length; i++) raw[i] = (ushort)(bytes[i * 2] | (bytes[i * 2 + 1] << 8));

            var grid = new float[GridY, GridX];
            for (int j = 0; j < GridY; j++)
                for (int i = 0; i < GridX; i++)
                {
                    int px = Mathf.Clamp((int)((i + 0.5f) * RawRes / GridX), 0, RawRes - 1);
                    int py = Mathf.Clamp((int)((j + 0.5f) * RawRes / GridY), 0, RawRes - 1);
                    grid[j, i] = raw[py * RawRes + px] / 65535f;
                }

            float SampleGrid(float u, float v)
            {
                float fx = u * (GridX - 1);
                float fy = (1f - v) * (GridY - 1);
                int x0 = Mathf.Clamp((int)fx, 0, GridX - 2), y0 = Mathf.Clamp((int)fy, 0, GridY - 2);
                float tx = fx - x0, ty = fy - y0;
                float a = Mathf.Lerp(grid[y0, x0], grid[y0, x0 + 1], tx);
                float b = Mathf.Lerp(grid[y0 + 1, x0], grid[y0 + 1, x0 + 1], tx);
                return Mathf.Lerp(a, b, ty);
            }

            var heights = new float[Res, Res];
            float lo = 1f, hi = 0f;
            for (int z = 0; z < Res; z++)
                for (int x = 0; x < Res; x++)
                {
                    float h = SampleGrid(x / (float)(Res - 1), z / (float)(Res - 1));
                    heights[z, x] = h;
                    if (h < lo) lo = h;
                    if (h > hi) hi = h;
                }
            data.SetHeights(0, 0, heights);
            log.AppendLine($"[RESTORE] heightmap {Res}² desde el DEM (normalizado {lo:F4}..{hi:F4})");

            // reasentar los árboles sobre la superficie restaurada
            var trees = data.treeInstances;
            data.SetTreeInstances(trees, true);
            log.AppendLine($"[RESTORE] {trees.Length} árboles reasentados");

            EditorUtility.SetDirty(data);
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            log.AppendLine("[RESTORE] escena guardada");
            Debug.Log(log.ToString());
        }
    }
}

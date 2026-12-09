using System.Collections.Generic;
using System.Text;
using Unity.AI.Navigation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace InterventionWars.EditorTools
{
    /// <summary>Sonda temporal: marcadores de ruta, terreno, arboles y capas de cada nivel.</summary>
    public static class AuraTrailScan
    {
        private const string Level1 = "Assets/Scenes/Level1_FogForest.unity";
        private const string Level2 = "Assets/Scenes/Level2_HydroDam.unity";
        private const string Level3 = "Assets/Scenes/Level3_CrestBastion.unity";

        public static void Scan1() => Scan(Level1);
        public static void Scan2() => Scan(Level2);
        public static void Scan3() => Scan(Level3);

        private static void Scan(string path)
        {
            var sb = new StringBuilder();
            EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
            sb.AppendLine($"[TRAIL] === {path} ===");

            var terrain = Terrain.activeTerrain;
            if (!terrain)
            {
                sb.AppendLine("[TRAIL] sin Terrain");
                Debug.Log(sb.ToString());
                return;
            }

            var data = terrain.terrainData;
            Vector3 origin = terrain.transform.position;
            Vector3 size = data.size;
            sb.AppendLine($"[TRAIL] terreno origen={origin.ToString("F0")} size={size.ToString("F1")} " +
                          $"res={data.heightmapResolution} capas={data.terrainLayers.Length}");
            foreach (var layer in data.terrainLayers)
                sb.AppendLine($"[TRAIL]   capa '{(layer ? layer.name : "null")}'");

            var trees = data.treeInstances;
            int pine = 0, other = 0;
            foreach (var tree in trees)
                if (tree.prototypeIndex == 0) pine++; else other++;
            sb.AppendLine($"[TRAIL] arboles={trees.Length} (proto0={pine}, otros={other})");

            var surfaces = Object.FindObjectsByType<NavMeshSurface>(FindObjectsSortMode.None);
            foreach (var surface in surfaces)
                sb.AppendLine($"[TRAIL] NavMeshSurface '{surface.name}' geom={surface.useGeometry} " +
                              $"layerMask=0x{surface.layerMask.value:X} navData={(surface.navMeshData ? surface.navMeshData.name : "null")}");

            foreach (var t in Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (!t.name.StartsWith("TP_")) continue;
                Vector3 local = t.position - origin;
                sb.AppendLine($"[TRAIL]   '{t.name}' mundo={t.position.ToString("F0")} " +
                              $"norm=({local.x / size.x:F3}, {local.z / size.z:F3}) " +
                              $"elev={local.y / size.y:F3}");
            }

            Debug.Log(sb.ToString());
        }
    }
}

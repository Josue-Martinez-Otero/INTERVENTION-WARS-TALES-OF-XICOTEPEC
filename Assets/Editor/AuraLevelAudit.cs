using System.Linq;
using System.Text;
using InterventionWars.Building;
using InterventionWars.DebugTools;
using InterventionWars.Economy;
using InterventionWars.Objectives;
using InterventionWars.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;

namespace InterventionWars.EditorTools
{
    public static class AuraLevelAudit
    {
        static readonly string[] Levels =
        {
            "Assets/Scenes/Level1_FogForest.unity",
            "Assets/Scenes/Level2_HydroDam.unity",
            "Assets/Scenes/Level3_CrestBastion.unity",
        };

        public static void Execute()
        {
            var sb = new StringBuilder();
            foreach (string path in Levels)
            {
                var sc = EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
                var roots = sc.GetRootGameObjects();
                sb.AppendLine("=== " + sc.name + "  roots=" + roots.Length);

                var terrain = Terrain.activeTerrain;
                if (terrain && terrain.terrainData)
                {
                    var d = terrain.terrainData;
                    sb.AppendLine($"  terreno '{terrain.name}' size={d.size} hm={d.heightmapResolution} arboles={d.treeInstanceCount} capas={d.terrainLayers.Length}");
                }
                else sb.AppendLine("  TERRENO INVALIDO");

                var managers = Object.FindObjectsByType<ResourceManager>();
                sb.AppendLine($"  ResourceManager={managers.Length}  HUD={Object.FindObjectsByType<RTSHudManager>().Length}  DebugPanel={Object.FindObjectsByType<EconomyDebugPanel>().Length}");
                sb.AppendLine($"  Mission={Object.FindObjectsByType<MissionObjectiveManager>().Length}  Building={Object.FindObjectsByType<BuildingSystem>().Length}");

                var structures = Object.FindObjectsByType<BuildableStructure>();
                sb.AppendLine($"  estructuras={structures.Length} ({string.Join(", ", structures.Select(s => s.name + ":" + s.Kind))})");

                var inhibitors = Object.FindObjectsByType<InhibitorCaptureNode>();
                sb.AppendLine($"  inhibidores={inhibitors.Length}");
                var nodes = Object.FindObjectsByType<ResourceNode>();
                sb.AppendLine($"  nodos de recurso={nodes.Length}");
                var purifier = Object.FindObjectsByType<WaterPurifierMinigame>();
                sb.AppendLine($"  purificador={purifier.Length}");
                var dome = Object.FindObjectsByType<GravitonShieldController>();
                foreach (var g in dome) sb.AppendLine($"  cupula '{g.name}' generadores={g.Generators?.Count ?? -1} integridad={g.Integrity:F2}");

                int tp = 0;
                foreach (var t in Object.FindObjectsByType<Transform>()) if (t.name.StartsWith("TP_")) tp++;
                sb.AppendLine($"  puntos tacticos TP_={tp}");

                var surface = Object.FindObjectsByType<Unity.AI.Navigation.NavMeshSurface>();
                sb.AppendLine($"  NavMeshSurface={surface.Length}");

                var tpBase = GameObject.Find("TP_BaseAliada");
                if (tpBase)
                {
                    if (NavMesh.SamplePosition(tpBase.transform.position, out var hit, 40f, NavMesh.AllAreas))
                        sb.AppendLine($"  base sobre NavMesh: si ({(tpBase.transform.position - hit.position).magnitude:F2} m)");
                    else sb.AppendLine("  base sobre NavMesh: NO");
                }
            }

            EditorSceneManager.OpenScene("Assets/Scenes/SampleScene.unity", OpenSceneMode.Single);
            Debug.Log("[AuraLevelAudit]\n" + sb);
        }
    }
}

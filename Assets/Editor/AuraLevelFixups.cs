using System.Text;
using InterventionWars.DebugTools;
using InterventionWars.Environment;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace InterventionWars.EditorTools
{
    /// <summary>
    /// Mantenimiento idempotente de los tres niveles:
    ///  - garantiza el NavMeshConformer en EconomyRoot (recoloca agentes y waypoints autorados fuera del NavMesh),
    ///  - deja MapDebugPanel.levelScenes con las cuatro escenas del proyecto.
    /// Abre cada escena y solo la guarda si de verdad tiene contenido (nunca guarda una escena vacía).
    /// </summary>
    public static class AuraLevelFixups
    {
        static readonly string[] Levels = { "Level1_FogForest", "Level2_HydroDam", "Level3_CrestBastion" };
        static readonly string[] ProjectScenes = { "Level1_FogForest", "Level2_HydroDam", "Level3_CrestBastion", "Sandbox_TestMap" };

        public static void Execute()
        {
            var log = new StringBuilder();

            foreach (var name in Levels)
            {
                var path = $"Assets/Scenes/{name}.unity";
                var scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
                int roots = scene.GetRootGameObjects().Length;
                var terrain = Object.FindAnyObjectByType<Terrain>();
                if (roots == 0 || !terrain)
                {
                    log.AppendLine($"{name}: escena vacia o sin terreno (roots={roots}) -> NO se guarda");
                    continue;
                }

                bool conformer = false;
                var economy = GameObject.Find("EconomyRoot");
                if (economy)
                {
                    if (!economy.GetComponent<NavMeshConformer>()) economy.AddComponent<NavMeshConformer>();
                    conformer = economy.GetComponent<NavMeshConformer>() != null;
                }

                int sceneEntries = 0;
                var panel = Object.FindAnyObjectByType<MapDebugPanel>();
                if (panel)
                {
                    var so = new SerializedObject(panel);
                    var list = so.FindProperty("levelScenes");
                    list.arraySize = ProjectScenes.Length;
                    for (int i = 0; i < ProjectScenes.Length; i++)
                        list.GetArrayElementAtIndex(i).stringValue = ProjectScenes[i];
                    so.ApplyModifiedPropertiesWithoutUndo();
                    sceneEntries = list.arraySize;
                }

                EditorSceneManager.MarkSceneDirty(scene);
                bool saved = EditorSceneManager.SaveScene(scene);
                log.AppendLine($"{name}: roots={roots} terreno={terrain.terrainData.size.x:F0}x{terrain.terrainData.size.z:F0} " +
                               $"conformer={conformer} levelScenes={sceneEntries} guardada={saved}");
            }

            Debug.Log("[AuraLevelFixups]\n" + log);
        }
    }
}

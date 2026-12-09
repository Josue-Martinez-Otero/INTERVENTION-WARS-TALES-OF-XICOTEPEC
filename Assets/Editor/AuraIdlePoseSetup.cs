using System.Text;
using InterventionWars.Units;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace InterventionWars.EditorTools
{
    /// <summary>
    /// Añade UnitIdlePose a los prefabs de unidad y a todas las unidades ya instanciadas en las tres
    /// escenas. Idempotente: no duplica el componente si ya está.
    /// </summary>
    public static class AuraIdlePoseSetup
    {
        private static readonly string[] UnitPrefabs =
        {
            "Assets/Prefabs/Heroes/Hero_MateoGris.prefab",
            "Assets/Prefabs/Heroes/Hero_ValeriaCerbero.prefab",
            "Assets/Prefabs/Heroes/Hero_DiegoGaleon.prefab",
            "Assets/Prefabs/Allies/Ally_DonRamiro.prefab",
            "Assets/Prefabs/Allies/Ally_DraSofia.prefab",
            "Assets/Prefabs/Allies/Ally_DronChispas.prefab",
            "Assets/Prefabs/Enemies/Enemy_SkeletonSoldier.prefab",
            "Assets/Prefabs/Enemies/Enemy_BlazonGuardian.prefab",
            "Assets/Prefabs/Enemies/Enemy_AscendedPraetorian.prefab",
        };

        private static readonly string[] Levels =
        {
            "Assets/Scenes/Level1_FogForest.unity",
            "Assets/Scenes/Level2_HydroDam.unity",
            "Assets/Scenes/Level3_CrestBastion.unity",
        };

        public static void Execute()
        {
            var sb = new StringBuilder();
            int prefabHits = 0, sceneHits = 0;

            foreach (string path in UnitPrefabs)
            {
                var asset = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (!asset) { sb.AppendLine($"  prefab ausente: {path}"); continue; }

                var contents = PrefabUtility.LoadPrefabContents(path);
                bool changed = false;
                foreach (var stats in contents.GetComponentsInChildren<UnitStats>(true))
                {
                    if (stats.GetComponent<UnitIdlePose>()) continue;
                    stats.gameObject.AddComponent<UnitIdlePose>();
                    prefabHits++;
                    changed = true;
                    sb.AppendLine($"  prefab {contents.name}: +UnitIdlePose en '{stats.gameObject.name}'");
                }

                if (changed) PrefabUtility.SaveAsPrefabAsset(contents, path);
                PrefabUtility.UnloadPrefabContents(contents);
            }

            foreach (string level in Levels)
            {
                var scene = EditorSceneManager.OpenScene(level, OpenSceneMode.Single);
                if (!scene.IsValid()) { sb.AppendLine($"  escena invalida: {level}"); continue; }

                int added = 0;
                foreach (var stats in Object.FindObjectsByType<UnitStats>(FindObjectsSortMode.None))
                {
                    if (stats.GetComponent<UnitIdlePose>()) continue;
                    stats.gameObject.AddComponent<UnitIdlePose>();
                    added++;
                }

                if (added > 0)
                {
                    EditorSceneManager.MarkSceneDirty(scene);
                    EditorSceneManager.SaveScene(scene);
                }
                sceneHits += added;
                sb.AppendLine($"  {scene.name}: +{added} UnitIdlePose");
            }

            Debug.Log($"[IdlePose] prefabs={prefabHits} escenas={sceneHits}\n{sb}");
        }
    }
}

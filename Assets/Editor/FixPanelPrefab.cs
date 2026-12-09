using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using InterventionWars.DebugTools;

public static class FixPanelPrefab
{
    static void SetArray(SerializedProperty prop, string folder, string[] names)
    {
        prop.arraySize = names.Length;
        for (int i = 0; i < names.Length; i++)
            prop.GetArrayElementAtIndex(i).objectReferenceValue = AssetDatabase.LoadAssetAtPath<GameObject>(folder + names[i] + ".prefab");
    }

    public static string Execute()
    {
        var log = new StringBuilder();
        const string path = "Assets/Prefabs/UI/Debug/MapDebugPanel.prefab";
        string[] heroes = { "Hero_MateoGris", "Hero_ValeriaCerbero", "Hero_DiegoGaleon" };
        string[] allies = { "Ally_DonRamiro", "Ally_DraSofia", "Ally_DronChispas" };
        string[] enemies = { "Enemy_SkeletonSoldier", "Enemy_BlazonGuardian", "Enemy_AscendedPraetorian" };

        var root = PrefabUtility.LoadPrefabContents(path);
        if (!root) { log.AppendLine("no se pudo abrir el prefab del panel"); return log.ToString(); }
        var comp = root.GetComponent<MapDebugPanel>();
        var so = new SerializedObject(comp);
        SetArray(so.FindProperty("heroPrefabs"), "Assets/Prefabs/Heroes/", heroes);
        SetArray(so.FindProperty("allyPrefabs"), "Assets/Prefabs/Allies/", allies);
        SetArray(so.FindProperty("enemyPrefabs"), "Assets/Prefabs/Enemies/", enemies);
        so.ApplyModifiedPropertiesWithoutUndo();
        PrefabUtility.SaveAsPrefabAsset(root, path);
        PrefabUtility.UnloadPrefabContents(root);
        log.AppendLine("arrays de prefabs asignados en el asset " + path);

        var scene = EditorSceneManager.OpenScene("Assets/Scenes/Sandbox_TestMap.unity", OpenSceneMode.Single);
        var instance = Object.FindAnyObjectByType<MapDebugPanel>();
        if (instance)
        {
            var iso = new SerializedObject(instance);
            SetArray(iso.FindProperty("heroPrefabs"), "Assets/Prefabs/Heroes/", heroes);
            SetArray(iso.FindProperty("allyPrefabs"), "Assets/Prefabs/Allies/", allies);
            SetArray(iso.FindProperty("enemyPrefabs"), "Assets/Prefabs/Enemies/", enemies);
            iso.ApplyModifiedPropertiesWithoutUndo();
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            log.AppendLine("instancia de la escena sincronizada");
        }
        AssetDatabase.SaveAssets();
        return log.ToString();
    }
}

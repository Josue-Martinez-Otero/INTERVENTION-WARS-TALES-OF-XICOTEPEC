using System.Collections.Generic;
using System.Text;
using Unity.AI.Navigation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;
using InterventionWars.DebugTools;
using InterventionWars.Environment;
using InterventionWars.Units;

public static class BuildSandboxAndPanel
{
    const string ScenePath = "Assets/Scenes/Sandbox_TestMap.unity";
    const string PanelPrefabPath = "Assets/Prefabs/UI/Debug/MapDebugPanel.prefab";

    static void EnsureFolder(string path)
    {
        if (AssetDatabase.IsValidFolder(path)) return;
        var parts = path.Split('/');
        string cur = parts[0];
        for (int i = 1; i < parts.Length; i++)
        {
            if (!AssetDatabase.IsValidFolder(cur + "/" + parts[i])) AssetDatabase.CreateFolder(cur, parts[i]);
            cur += "/" + parts[i];
        }
    }

    static float HillHeight(float nx, float nz)
    {
        float hill = Mathf.Exp(-((nx - 0.68f) * (nx - 0.68f) + (nz - 0.62f) * (nz - 0.62f)) * 22f) * 10f;
        float ridge = Mathf.SmoothStep(0f, 1f, 1f - Mathf.Abs(nz - 0.25f) * 3f) * 3.5f;
        float noise = Mathf.PerlinNoise(nx * 4f, nz * 4f) * 1.2f;
        return Mathf.Max(0.2f, hill + ridge * 0.4f + noise);
    }

    public static string Execute()
    {
        var log = new StringBuilder();
        EnsureFolder("Assets/Scenes");
        EnsureFolder("Assets/Prefabs/UI/Debug");
        EnsureFolder("Assets/Materials/Terrain");
        EnsureFolder("Assets/Data/Terrain");

        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

        // ---------- Terreno ----------
        var data = new TerrainData();
        data.heightmapResolution = 257;
        data.size = new Vector3(200f, 14f, 200f);
        var heights = new float[257, 257];
        for (int z = 0; z < 257; z++)
            for (int x = 0; x < 257; x++)
                heights[z, x] = HillHeight(x / 256f, z / 256f) / 14f;
        data.SetHeights(0, 0, heights);
        AssetDatabase.CreateAsset(data, "Assets/Data/Terrain/Sandbox_TerrainData.asset");

        var terrainGO = Terrain.CreateTerrainGameObject(data);
        terrainGO.name = "Terrain_Sandbox";
        terrainGO.layer = LayerMask.NameToLayer("Ground");
        var terrain = terrainGO.GetComponent<Terrain>();
        var urpTerrain = Shader.Find("Universal Render Pipeline/Terrain/Lit");
        if (urpTerrain)
        {
            var mat = new Material(urpTerrain) { name = "M_Terrain_Sandbox" };
            string matPath = "Assets/Materials/Terrain/M_Terrain_Sandbox.mat";
            AssetDatabase.DeleteAsset(matPath);
            AssetDatabase.CreateAsset(mat, matPath);
            terrain.materialTemplate = mat;
        }
        else log.AppendLine("aviso: shader de terreno URP no encontrado");

        // ---------- Luz y ambiente ----------
        var sunGO = new GameObject("Directional Light", typeof(Light));
        var sun = sunGO.GetComponent<Light>();
        sun.type = LightType.Directional;
        sun.color = new Color(0.85f, 0.9f, 1f);
        sun.intensity = 1.15f;
        sun.shadows = LightShadows.Soft;
        sunGO.transform.rotation = Quaternion.Euler(42f, -35f, 0f);

        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.ExponentialSquared;
        RenderSettings.fogDensity = 0.012f;
        RenderSettings.fogColor = new Color(0.62f, 0.68f, 0.75f);
        RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Trilight;
        RenderSettings.ambientSkyColor = new Color(0.45f, 0.5f, 0.58f);
        RenderSettings.ambientEquatorColor = new Color(0.3f, 0.33f, 0.36f);
        RenderSettings.ambientGroundColor = new Color(0.12f, 0.13f, 0.14f);

        // ---------- Cámara ----------
        var camGO = new GameObject("Main Camera", typeof(Camera), typeof(AudioListener));
        camGO.tag = "MainCamera";
        var cam = camGO.GetComponent<Camera>();
        cam.fieldOfView = 50f;
        cam.farClipPlane = 800f;
        camGO.transform.position = new Vector3(0f, 32f, -26f);
        camGO.transform.LookAt(new Vector3(0f, 2f, 0f));
        var look = camGO.AddComponent<LookAtPoint>();
        look.SetTarget(new Vector3(0f, 2f, 0f));

        // ---------- Puntos tácticos ----------
        Vector3 basePos = new Vector3(20f, 0f, 10f);
        Vector3 hillPos = new Vector3(36f, 0f, 24f);
        basePos.y = terrain.SampleHeight(basePos) + 0.05f;
        hillPos.y = terrain.SampleHeight(hillPos) + 0.05f;

        var baseTP = new GameObject("TP_BaseAliada");
        baseTP.transform.position = basePos;
        var tpA = baseTP.AddComponent<TacticalPoint>();
        var soA = new SerializedObject(tpA);
        soA.FindProperty("label").stringValue = "Base Aliada";
        soA.FindProperty("category").enumValueIndex = (int)TacticalPointCategory.AlliedBase;
        soA.ApplyModifiedPropertiesWithoutUndo();

        var hillTP = new GameObject("TP_ColinaTactica");
        hillTP.transform.position = hillPos;
        var tpB = hillTP.AddComponent<TacticalPoint>();
        var soB = new SerializedObject(tpB);
        soB.FindProperty("label").stringValue = "Colina Táctica (HighGround)";
        soB.FindProperty("category").enumValueIndex = (int)TacticalPointCategory.Objective;
        soB.ApplyModifiedPropertiesWithoutUndo();

        // ---------- Zona de niebla ----------
        var fogZone = new GameObject("FogStealthZone_Bosque");
        fogZone.transform.position = new Vector3(14f, terrain.SampleHeight(new Vector3(14f, 0f, 22f)) + 2f, 22f);
        var box = fogZone.AddComponent<BoxCollider>();
        box.isTrigger = true;
        box.size = new Vector3(18f, 5f, 18f);
        fogZone.AddComponent<FogAndStealthZone>();

        // ---------- NavMesh ----------
        var navGO = new GameObject("NavMeshSurface");
        var surface = navGO.AddComponent<NavMeshSurface>();
        surface.collectObjects = CollectObjects.All;
        surface.useGeometry = NavMeshCollectGeometry.RenderMeshes;
        surface.layerMask = ~0;
        var bs = NavMesh.GetSettingsByID(surface.agentTypeID);
        log.AppendLine($"agente NavMesh: radius={bs.agentRadius} height={bs.agentHeight} slope={bs.agentSlope}");
        surface.BuildNavMesh();
        log.AppendLine("NavMesh horneado");

        // ---------- Prefabs de unidades ----------
        var heroes = new[] { "Hero_MateoGris", "Hero_ValeriaCerbero", "Hero_DiegoGaleon" };
        var allies = new[] { "Ally_DonRamiro", "Ally_DraSofia", "Ally_DronChispas" };
        var enemies = new[] { "Enemy_SkeletonSoldier", "Enemy_BlazonGuardian", "Enemy_AscendedPraetorian" };

        var squad = new GameObject("Squad_Coalicion").transform;
        var enemyRoot = new GameObject("Enemies_Ascended").transform;

        GameObject Spawn(string folder, string name, Vector3 p, Transform parent)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/Prefabs/{folder}/{name}.prefab");
            if (!prefab) { log.AppendLine("falta prefab " + name); return null; }
            var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            go.transform.SetParent(parent, false);
            p.y = terrain.SampleHeight(p) + 0.3f;
            go.transform.position = p;
            return go;
        }

        for (int i = 0; i < heroes.Length; i++)
            Spawn("Heroes", heroes[i], basePos + new Vector3(i * 2.2f, 0f, 0f), squad);
        for (int i = 0; i < allies.Length; i++)
            Spawn("Allies", allies[i], basePos + new Vector3(i * 2.2f, 0f, 3.5f), squad);
        for (int i = 0; i < enemies.Length; i++)
        {
            var e = Spawn("Enemies", enemies[i], hillPos + new Vector3((i - 1) * 3f, 0f, (i - 1) * 2f), enemyRoot);
            if (e && e.transform.position.y < hillPos.y - 1f) e.transform.position = hillPos + Vector3.up * 0.3f;
        }

        // ---------- Prefab del panel de debug ----------
        var panelGO = new GameObject("MapDebugPanel");
        var panel = panelGO.AddComponent<MapDebugPanel>();
        var pso = new SerializedObject(panel);
        pso.FindProperty("visibleOnStart").boolValue = true;
        pso.ApplyModifiedPropertiesWithoutUndo();
        panelGO.transform.SetParent(null);

        var savedPanel = PrefabUtility.SaveAsPrefabAsset(panelGO, PanelPrefabPath);
        Object.DestroyImmediate(panelGO);
        if (savedPanel)
        {
            var instance = (GameObject)PrefabUtility.InstantiatePrefab(savedPanel);
            instance.name = "MapDebugPanel";
            var comp = instance.GetComponent<MapDebugPanel>();
            var iso = new SerializedObject(comp);
            SetArray(iso.FindProperty("heroPrefabs"), "Assets/Prefabs/Heroes/", heroes);
            SetArray(iso.FindProperty("allyPrefabs"), "Assets/Prefabs/Allies/", allies);
            SetArray(iso.FindProperty("enemyPrefabs"), "Assets/Prefabs/Enemies/", enemies);
            iso.ApplyModifiedPropertiesWithoutUndo();
            log.AppendLine("panel instanciado en la escena");
        }
        else log.AppendLine("ERROR: no se pudo crear " + PanelPrefabPath);

        // ---------- Guardado ----------
        EditorSceneManager.SaveScene(scene, ScenePath);

        var scenes = new List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
        if (!scenes.Exists(s => s.path == ScenePath))
        {
            scenes.Insert(0, new EditorBuildSettingsScene(ScenePath, true));
            EditorBuildSettings.scenes = scenes.ToArray();
        }
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        log.AppendLine("escena guardada en " + ScenePath + " y añadida a Build Settings");
        return log.ToString();
    }

    static void SetArray(SerializedProperty prop, string folder, string[] names)
    {
        prop.arraySize = names.Length;
        for (int i = 0; i < names.Length; i++)
            prop.GetArrayElementAtIndex(i).objectReferenceValue = AssetDatabase.LoadAssetAtPath<GameObject>(folder + names[i] + ".prefab");
    }
}

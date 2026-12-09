using System.Collections.Generic;
using System.Text;
using InterventionWars.CameraControl;
using InterventionWars.DebugTools;
using InterventionWars.Environment;
using InterventionWars.Units;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;

// Capa tactica del Nivel 2: camara RTS, puntos tacticos, unidades y MapDebugPanel.
//
// Replica la estructura del Nivel 1 (TacticalLayer / Points / PatrolRoutes / Squads / MapDebugPanel)
// pero sobre la geografia de Necaxa: base aliada en el inicio de la trocha, patrullas en el altiplano
// y en la bajada, y un destacamento ascendido custodiando la corona de la presa.
//
// Todas las posiciones se proyectan al NavMesh ya horneado: la escena del Nivel 2 tiene 492 m de
// desnivel y colocar a mano sobre el heightmap deja unidades fuera de la malla.
public static class BuildLevel2TacticalLayer
{
    const string HeroesPath = "Assets/Prefabs/Heroes/";
    const string AlliesPath = "Assets/Prefabs/Allies/";
    const string EnemiesPath = "Assets/Prefabs/Enemies/";
    const string PanelPath = "Assets/Prefabs/UI/Debug/MapDebugPanel.prefab";

    static readonly string[] HeroPrefabs = { "Hero_MateoGris", "Hero_ValeriaCerbero", "Hero_DiegoGaleon" };
    static readonly string[] AllyPrefabs = { "Ally_DonRamiro", "Ally_DraSofia", "Ally_DronChispas" };
    static readonly string[] EnemyPrefabs = { "Enemy_SkeletonSoldier", "Enemy_BlazonGuardian", "Enemy_AscendedPraetorian" };

    // puntos tacticos (x, z de mundo; la Y se proyecta)
    static readonly (string name, string label, TacticalPointCategory cat, float x, float z)[] Points =
    {
        ("TP_BaseAliada",     "Base Aliada - Inicio de la Trocha",       TacticalPointCategory.AlliedBase, 185f, -249f),
        ("TP_TrochaHorquilla","Trocha - Horquilla Norte",                 TacticalPointCategory.Objective,  460f,  237f),
        ("TP_TrochaBajada",   "Trocha - Bajada a la Cerrada",            TacticalPointCategory.Objective,  609f, -232f),
        ("TP_FinTrocha",      "Fin de la Trocha - Fondo Seco",           TacticalPointCategory.Objective,  751f, -249f),
        ("TP_CrestaPresa",    "Corona de la Presa - Centro",             TacticalPointCategory.Objective,  730f, -186f),
        ("TP_CoronaEste",     "Corona de la Presa - Estribo Este",       TacticalPointCategory.Boss,       800f, -186f),
        ("TP_SpawnAscendidos","Spawn Los Ascendidos - Estribo Este",     TacticalPointCategory.Spawn,      806f, -205f),
    };

    public static string Execute()
    {
        var log = new StringBuilder();
        var terrain = Terrain.activeTerrain;
        if (!terrain) return "no hay Terrain activo";
        string scenePath = EditorSceneManager.GetActiveScene().path;
        log.AppendLine("escena: " + scenePath);

        Vector3 Ground(float x, float z)
        {
            var p = new Vector3(x, 0f, z);
            p.y = terrain.SampleHeight(p) + terrain.transform.position.y;
            return p;
        }

        Vector3 Snap(Vector3 p, string what, float radius = 60f)
        {
            if (NavMesh.SamplePosition(p, out NavMeshHit hit, radius, NavMesh.AllAreas))
            {
                if (hit.distance > 1f)
                    log.AppendLine($"  {what}: proyectado {hit.distance:F1} m -> ({hit.position.x:F0}, {hit.position.y:F1}, {hit.position.z:F0})");
                return hit.position;
            }
            log.AppendLine($"  AVISO {what}: sin NavMesh en {radius:F0} m, se deja sobre el terreno");
            return p;
        }

        // ------------------------------------------------------------ 0. capa tactica limpia
        var oldLayer = GameObject.Find("TacticalLayer");
        if (oldLayer) { Object.DestroyImmediate(oldLayer); log.AppendLine("TacticalLayer anterior eliminada (capa generada)"); }

        var layerGO = new GameObject("TacticalLayer");
        var pointsRoot = new GameObject("Points").transform; pointsRoot.SetParent(layerGO.transform, false);
        var routesRoot = new GameObject("PatrolRoutes").transform; routesRoot.SetParent(layerGO.transform, false);
        var squadsRoot = new GameObject("Squads").transform; squadsRoot.SetParent(layerGO.transform, false);
        var enemiesRoot = new GameObject("Enemies").transform; enemiesRoot.SetParent(layerGO.transform, false);

        // ------------------------------------------------------------ 1. camara RTS
        var camGO = GameObject.Find("Main Camera");
        if (!camGO) return "no encuentro Main Camera";
        var cam = camGO.GetComponent<Camera>();

        // Encuadre de apertura: la corona de la presa desde el norte, con el vaso al fondo. Se elige un
        // foco dentro del mapa y una distancia que deja la camara dentro de la huella del terreno: la
        // base aliada esta a 27 m del borde sur y cualquier camara detras de ella cae fuera del mapa.
        Vector3 baseGround = Ground(185f, -249f);
        Vector3 openingFocus = Ground(730f, -186f);
        const float yaw = 131f, pitch = 55f, distance = 560f;
        Vector3 forward = Quaternion.Euler(pitch, yaw, 0f) * Vector3.forward;
        camGO.transform.SetPositionAndRotation(openingFocus - forward * distance, Quaternion.Euler(pitch, yaw, 0f));
        log.AppendLine($"camara de apertura: pos={camGO.transform.position} rot={camGO.transform.eulerAngles} fov={(cam ? cam.fieldOfView : 0f)}");

        var rts = camGO.GetComponent<RTSCameraController>() ?? camGO.AddComponent<RTSCameraController>();
        var camSo = new SerializedObject(rts);
        SetFloat(camSo, "minDistance", 18f);
        SetFloat(camSo, "maxDistance", 620f);          // mapa de 2.176 x 553 m: mas alcance que el Nivel 1
        SetFloat(camSo, "zoomStep", 0.12f);
        SetFloat(camSo, "minPitch", 22f);
        SetFloat(camSo, "maxPitch", 80f);
        SetFloat(camSo, "panSpeed", 90f);
        SetFloat(camSo, "panReferenceDistance", 60f);
        SetFloat(camSo, "edgeScrollPixels", 12f);
        SetFloat(camSo, "rotationSpeed", 90f);
        SetFloat(camSo, "dragRotationSpeed", 4.5f);
        SetFloat(camSo, "smoothTime", 0.12f);
        var terrainProp = camSo.FindProperty("terrain");
        if (terrainProp != null) terrainProp.objectReferenceValue = terrain;
        SetFloat(camSo, "terrainMargin", 12f);
        SetFloat(camSo, "minHeightAboveGround", 6f);
        camSo.ApplyModifiedPropertiesWithoutUndo();
        log.AppendLine($"RTSCameraController en Main Camera (terrain={terrain.name}, maxDistance 620)");

        // ------------------------------------------------------------ 2. puntos tacticos
        foreach (var p in Points)
        {
            var go = new GameObject(p.name);
            go.transform.SetParent(pointsRoot, false);
            go.transform.position = Snap(Ground(p.x, p.z), p.name);
            var tp = go.AddComponent<TacticalPoint>();
            var so = new SerializedObject(tp);
            so.FindProperty("label").stringValue = p.label;
            so.FindProperty("category").enumValueIndex = (int)p.cat;
            so.ApplyModifiedPropertiesWithoutUndo();
            log.AppendLine($"punto {p.name} [{p.cat}] en {go.transform.position}");
        }

        // ------------------------------------------------------------ 3. rutas de patrulla
        Transform MakeRoute(string name, params (float x, float z)[] nodes)
        {
            var route = new GameObject(name).transform;
            route.SetParent(routesRoot, false);
            for (int i = 0; i < nodes.Length; i++)
            {
                var wp = new GameObject($"{name}_WP{i}").transform;
                wp.SetParent(route, false);
                wp.position = Snap(Ground(nodes[i].x, nodes[i].z), $"{name}_WP{i}");
            }
            return route;
        }

        // La ruta A va por la cinta de la trocha (altiplano): es terreno ya tallado y transitable.
        var routeA = MakeRoute("Ruta_A_Altiplano", (247f, -127f), (310f, -5f), (372f, 116f));
        // La ruta B cubre el fondo seco y el pie del talud de la presa.
        var routeB = MakeRoute("Ruta_B_Cerrada", (656f, -238f), (703f, -243f), (730f, -210f));

        // ------------------------------------------------------------ 4. unidades
        GameObject Spawn(string assetPath, string name, Vector3 position, float yawDeg, Transform parent)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(assetPath);
            if (!prefab) { log.AppendLine("  AVISO: falta el prefab " + assetPath); return null; }
            var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
            go.name = name;
            go.transform.SetPositionAndRotation(position, Quaternion.Euler(0f, yawDeg, 0f));
            return go;
        }

        Vector3 Ring(Vector3 center, int index, int total, float radius) =>
            center + new Vector3(Mathf.Cos(index * Mathf.PI * 2f / total), 0f, Mathf.Sin(index * Mathf.PI * 2f / total)) * radius;

        int spawned = 0;

        // Base aliada: 3 heroes y 3 aliados alrededor del TP_BaseAliada
        for (int i = 0; i < HeroPrefabs.Length; i++)
        {
            var p = Snap(Ring(baseGround, i, HeroPrefabs.Length, 3.5f), $"Hero_{i:00}");
            if (Spawn(HeroesPath + HeroPrefabs[i] + ".prefab", $"Hero_{i:00}", p, 27f, squadsRoot)) spawned++;
        }
        for (int i = 0; i < AllyPrefabs.Length; i++)
        {
            var p = Snap(Ring(baseGround, i, AllyPrefabs.Length, 6.5f), $"Ally_{i:00}");
            if (Spawn(AlliesPath + AllyPrefabs[i] + ".prefab", $"Ally_{i:00}", p, 27f, squadsRoot)) spawned++;
        }

        // Destacamento ascendido en la corona de la presa (este)
        Vector3 crestEast = Snap(Ground(795f, -188f), "destacamento corona");
        for (int i = 0; i < EnemyPrefabs.Length; i++)
        {
            var p = Snap(Ring(crestEast, i, EnemyPrefabs.Length, 2.5f), $"Ascendido_01_{EnemyPrefabs[i]}");
            if (Spawn(EnemiesPath + EnemyPrefabs[i] + ".prefab", $"Ascendido_01_{EnemyPrefabs[i]}", p, 200f, enemiesRoot)) spawned++;
        }

        // Destacamento ascendido en la horquilla norte de la trocha
        Vector3 junction = Snap(Ground(460f, 230f), "destacamento horquilla");
        for (int i = 0; i < EnemyPrefabs.Length; i++)
        {
            var p = Snap(Ring(junction, i, EnemyPrefabs.Length, 2.5f), $"Ascendido_02_{EnemyPrefabs[i]}");
            if (Spawn(EnemiesPath + EnemyPrefabs[i] + ".prefab", $"Ascendido_02_{EnemyPrefabs[i]}", p, 200f, enemiesRoot)) spawned++;
        }

        // Patrullas con waypoints
        void AddPatrol(string label, Transform route, string[] prefabs, Vector3 start, float yawDeg, int skipLast = 0)
        {
            var waypoints = new List<Transform>();
            foreach (Transform t in route) waypoints.Add(t);
            if (skipLast > 0) waypoints.RemoveRange(waypoints.Count - skipLast, skipLast);

            for (int i = 0; i < prefabs.Length; i++)
            {
                var p = Snap(Ring(start, i, prefabs.Length, 2f), label + "_" + prefabs[i]);
                var go = Spawn(EnemiesPath + prefabs[i] + ".prefab", $"{label}_{prefabs[i]}", p, yawDeg, enemiesRoot);
                if (!go) continue;
                spawned++;

                var patrol = go.GetComponent<EnemyPatrol>();
                if (!patrol) patrol = go.AddComponent<EnemyPatrol>();
                var so = new SerializedObject(patrol);
                var wpProp = so.FindProperty("waypoints");
                wpProp.arraySize = waypoints.Count;
                for (int w = 0; w < waypoints.Count; w++)
                    wpProp.GetArrayElementAtIndex(w).objectReferenceValue = waypoints[w];
                so.ApplyModifiedPropertiesWithoutUndo();
                log.AppendLine($"  patrulla {go.name}: {waypoints.Count} waypoints en {route.name}");
            }
        }

        AddPatrol("Patrol_A", routeA, new[] { "Enemy_SkeletonSoldier", "Enemy_BlazonGuardian", "Enemy_SkeletonSoldier" },
                  Ground(247f, -127f), 27f);
        AddPatrol("Patrol_B", routeB, new[] { "Enemy_SkeletonSoldier", "Enemy_SkeletonSoldier" },
                  Ground(656f, -238f), 250f);

        // ------------------------------------------------------------ 5. MapDebugPanel
        var panelPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(PanelPath);
        if (panelPrefab)
        {
            var panelGO = (GameObject)PrefabUtility.InstantiatePrefab(panelPrefab, layerGO.transform);
            panelGO.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            var panel = panelGO.GetComponent<MapDebugPanel>();
            var so = new SerializedObject(panel);
            var scenes = so.FindProperty("levelScenes");
            var names = new[] { "Level1_FogForest", "Level2_HydroDam", "Level3_CrestBastion", "Sandbox_TestMap" };
            scenes.arraySize = names.Length;
            for (int i = 0; i < names.Length; i++) scenes.GetArrayElementAtIndex(i).stringValue = names[i];
            so.FindProperty("visibleOnStart").boolValue = true;
            so.ApplyModifiedPropertiesWithoutUndo();
            log.AppendLine($"MapDebugPanel instanciado: levelScenes = {string.Join(", ", names)}");
        }
        else log.AppendLine("AVISO: no encuentro el prefab del MapDebugPanel");

        log.AppendLine($"unidades colocadas: {spawned} (3 heroes, 3 aliados, 6 ascendidos en destacamentos, 5 en patrulla)");

        // ------------------------------------------------------------ 6. guardar
        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        EditorSceneManager.SaveScene(EditorSceneManager.GetActiveScene());
        log.AppendLine("escena guardada");
        Debug.Log("[L2TACTICAL]\n" + log);
        return log.ToString();
    }

    static void SetFloat(SerializedObject so, string field, float value)
    {
        var p = so.FindProperty(field);
        if (p != null) p.floatValue = value;
    }
}

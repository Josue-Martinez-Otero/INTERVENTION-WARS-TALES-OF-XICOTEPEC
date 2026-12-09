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

/// <summary>
/// Capa tactica del Nivel 1 (Emboscada en el Bosque de Niebla) sobre el terreno DEM ya construido.
/// Orden obligatorio: Place -> Bake -> SpawnUnits.
/// El NavMesh se hornea ANTES de instanciar unidades para que las mallas de los personajes
/// no se rastericen como geometria y perforen la malla de navegacion.
/// </summary>
public static class BuildLevel1TacticalLayer
{
    const string ScenePath = "Assets/Scenes/Level1_FogForest.unity";
    const string RootName = "TacticalLayer";
    const string PanelPrefabPath = "Assets/Prefabs/UI/Debug/MapDebugPanel.prefab";

    const int GridX = 48;
    const int GridZ = 24;

    static readonly string[] Heroes = { "Hero_MateoGris", "Hero_ValeriaCerbero", "Hero_DiegoGaleon" };
    static readonly string[] Allies = { "Ally_DonRamiro", "Ally_DraSofia", "Ally_DronChispas" };

    struct Cell
    {
        public float u, v, slope, elev;
        public int trees;
        public Vector3 world;
    }

    // ==================================================================== 1
    public static string Place()
    {
        var log = new StringBuilder();
        var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        var terrain = Object.FindAnyObjectByType<Terrain>();
        if (!terrain) return "ERROR: no hay Terrain en " + ScenePath;

        var data = terrain.terrainData;
        var cells = BuildCells(terrain);
        log.AppendLine($"terreno={terrain.name} size={data.size.x:F0}x{data.size.z:F0} m celdas={cells.Count} arboles={data.treeInstances.Length}");

        var previous = GameObject.Find(RootName);
        if (previous) Object.DestroyImmediate(previous);
        var layer = new GameObject(RootName).transform;
        var points = Child(layer, "Points");
        var zones = Child(layer, "FogZones");
        var routes = Child(layer, "PatrolRoutes");

        // ---------- Base aliada: fondo de valle plano del suroeste ----------
        bool hasBase = false;
        Cell baseCell = default;
        foreach (var c in cells)
        {
            if (c.u < 0.04f || c.u > 0.34f || c.v < 0.04f || c.v > 0.34f) continue;
            if (c.slope > 10f) continue;
            if (!hasBase || c.elev < baseCell.elev) { baseCell = c; hasBase = true; }
        }
        if (!hasBase) return "ERROR: no hay celda plana en el suroeste para la base";
        var basePos = baseCell.world;
        log.AppendLine($"Base Aliada: u={baseCell.u:F2} v={baseCell.v:F2} slope={baseCell.slope:F1} elev={baseCell.elev:F2} -> {basePos}");

        // ---------- Inhibidores: claros elevados sin arbolado ----------
        // Escalera de criterios: el terreno tiene 22.7% de roca y bosque denso, asi que los
        // claros planos escasean; se relaja hasta reunir los 3 objetivos.
        var objectives = new List<Cell>();
        float[][] ladder =
        {
            new[] { 12f, 1f, 0.35f, 230f, 300f },
            new[] { 15f, 2f, 0.25f, 190f, 260f },
            new[] { 18f, 3f, 0.15f, 160f, 220f },
            new[] { 22f, 4f, 0.10f, 130f, 180f }
        };

        for (int step = 0; step < ladder.Length && objectives.Count < 3; step++)
        {
            float maxSlope = ladder[step][0];
            int maxTrees = (int)ladder[step][1];
            float minElev = ladder[step][2];
            float minSep = ladder[step][3];
            float minFromBase = ladder[step][4];

            var candidates = new List<Cell>();
            foreach (var c in cells)
                if (c.slope <= maxSlope && c.trees <= maxTrees && c.elev >= minElev) candidates.Add(c);
            candidates.Sort((a, b) => b.elev.CompareTo(a.elev));

            foreach (var c in candidates)
            {
                if (Vector3.Distance(c.world, basePos) < minFromBase) continue;
                bool tooClose = false;
                foreach (var o in objectives)
                    if (Vector3.Distance(o.world, c.world) < minSep) { tooClose = true; break; }
                if (tooClose) continue;
                objectives.Add(c);
                if (objectives.Count == 3) break;
            }
            log.AppendLine($"paso {step + 1} de seleccion de inhibidores (slope<={maxSlope}, arboles<={maxTrees}): {objectives.Count} claros");
        }
        if (objectives.Count < 3) log.AppendLine($"AVISO: solo {objectives.Count} claros validos para inhibidores");

        // ---------- Zona de emboscada: bosque denso lejos de la base ----------
        bool hasAmbush = false;
        Cell ambush = default;
        foreach (var c in cells)
        {
            if (c.trees < 5 || c.slope > 25f) continue;
            if (Vector3.Distance(c.world, basePos) < 250f) continue;
            if (!hasAmbush || c.trees > ambush.trees ||
                (c.trees == ambush.trees && c.world.sqrMagnitude < ambush.world.sqrMagnitude))
            { ambush = c; hasAmbush = true; }
        }
        if (!hasAmbush) return "ERROR: no se encontro bosque denso para la emboscada";
        log.AppendLine($"Emboscada: trees={ambush.trees} slope={ambush.slope:F1} -> {ambush.world}");

        // ---------- Spawn de Los Ascendidos: borde norte ----------
        bool hasSpawn = false;
        Cell spawn = default;
        foreach (var c in cells)
        {
            if (c.v < 0.78f || c.slope > 18f) continue;
            float d = Vector3.Distance(c.world, basePos);
            if (!hasSpawn || d > Vector3.Distance(spawn.world, basePos)) { spawn = c; hasSpawn = true; }
        }
        if (!hasSpawn) return "ERROR: no hay borde norte transitable para el spawn enemigo";

        // ---------- Puntos tacticos ----------
        MakePoint(points, "TP_BaseAliada", basePos, "Base Aliada - Campamento de la Coalicion", TacticalPointCategory.AlliedBase);
        for (int i = 0; i < objectives.Count; i++)
            MakePoint(points, $"TP_Inhibidor_{i + 1:00}", objectives[i].world,
                      $"Inhibidor Ascendido {i + 1:00} (claro elevado)", TacticalPointCategory.Objective);
        MakePoint(points, "TP_ZonaEmboscada", ambush.world, "Zona de Emboscada - Bosque de Niebla", TacticalPointCategory.Objective);
        MakePoint(points, "TP_SpawnAscendidos", spawn.world, "Spawn Los Ascendidos - Cresta Norte", TacticalPointCategory.Spawn);

        // ---------- Zonas de niebla / sigilo sobre bosque denso ----------
        var forest = new List<Cell>();
        foreach (var c in cells)
        {
            if (c.trees < 5 || c.slope > 28f) continue;
            if (Vector3.Distance(c.world, basePos) < 150f) continue;
            forest.Add(c);
        }
        forest.Sort((a, b) =>
        {
            float da = Vector3.Distance(a.world, ambush.world) * 0.5f - a.trees * 6f;
            float db = Vector3.Distance(b.world, ambush.world) * 0.5f - b.trees * 6f;
            return da.CompareTo(db);
        });

        var chosen = new List<Cell>();
        foreach (var c in forest)
        {
            bool tooClose = false;
            foreach (var o in chosen)
                if (Vector3.Distance(o.world, c.world) < 130f) { tooClose = true; break; }
            if (tooClose) continue;
            chosen.Add(c);
            if (chosen.Count == 5) break;
        }
        for (int i = 0; i < chosen.Count; i++)
        {
            var size = new Vector3(110f, 80f, 110f);
            var center = chosen[i].world + Vector3.up * 25f;
            MakeFogZone(zones, $"FogZone_{i + 1:00}", center, size);
            log.AppendLine($"FogZone_{i + 1:00}: {chosen[i].world} arboles={chosen[i].trees} slope={chosen[i].slope:F1}");
        }

        // ---------- Rutas de patrulla ----------
        var routeA = MakeRoute(routes, "Route_A_Inhibidores", objectives.Count > 0 ? objectives[0].world : ambush.world, 70f, 4, terrain);
        var routeB = MakeRoute(routes, "Route_B_Emboscada", ambush.world, 55f, 4, terrain);
        log.AppendLine($"Route_A: {CountWaypoints(routeA)} waypoints, Route_B: {CountWaypoints(routeB)} waypoints");

        // ---------- Camara: encuadre inicial sobre la base ----------
        var cam = Camera.main ? Camera.main : Object.FindAnyObjectByType<Camera>();
        if (cam)
        {
            if (!cam.GetComponent<RTSCameraFocusTarget>()) cam.gameObject.AddComponent<RTSCameraFocusTarget>();
            var look = cam.GetComponent<LookAtPoint>();
            if (!look) look = cam.gameObject.AddComponent<LookAtPoint>();
            var aim = basePos + Vector3.up * 15f;
            cam.transform.position = basePos + new Vector3(0f, 120f, -150f);
            cam.transform.LookAt(aim);
            look.SetTarget(aim);
            cam.farClipPlane = Mathf.Max(cam.farClipPlane, 3000f);
            log.AppendLine($"camara encuadrada sobre la base: {cam.transform.position}");
        }
        else log.AppendLine("AVISO: escena sin camara");

        // ---------- Panel de debug ----------
        var panelPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(PanelPrefabPath);
        if (!panelPrefab) log.AppendLine("ERROR: falta " + PanelPrefabPath);
        else
        {
            var inst = (GameObject)PrefabUtility.InstantiatePrefab(panelPrefab);
            inst.name = "MapDebugPanel";
            inst.transform.SetParent(layer, false);
            var comp = inst.GetComponent<MapDebugPanel>();
            var so = new SerializedObject(comp);
            so.FindProperty("visibleOnStart").boolValue = true;
            SetGameObjectArray(so.FindProperty("heroPrefabs"), "Assets/Prefabs/Heroes/", Heroes);
            SetGameObjectArray(so.FindProperty("allyPrefabs"), "Assets/Prefabs/Allies/", Allies);
            var sceneIds = new[] { "Level1_FogForest", "Level2_HydroDam", "Level3_CrestBastion", "Sandbox_TestMap" };
            var scenes = so.FindProperty("levelScenes");
            scenes.arraySize = sceneIds.Length;
            for (int i = 0; i < sceneIds.Length; i++) scenes.GetArrayElementAtIndex(i).stringValue = sceneIds[i];
            so.ApplyModifiedPropertiesWithoutUndo();
            log.AppendLine("MapDebugPanel instanciado y cableado");
        }

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        log.AppendLine("escena guardada (sin unidades: se instancian tras el horneado)");
        return log.ToString();
    }

    // ==================================================================== 2
    public static string Bake()
    {
        var log = new StringBuilder();
        var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        var surface = Object.FindAnyObjectByType<NavMeshSurface>();
        if (!surface) return "ERROR: no hay NavMeshSurface en " + ScenePath;

        surface.collectObjects = CollectObjects.All;
        surface.useGeometry = NavMeshCollectGeometry.RenderMeshes;
        surface.layerMask = ~0;
        surface.overrideVoxelSize = true;
        surface.voxelSize = 0.34f;
        surface.overrideTileSize = false;
        surface.minRegionArea = 2f;

        var sw = System.Diagnostics.Stopwatch.StartNew();
        surface.BuildNavMesh();
        sw.Stop();

        var tri = NavMesh.CalculateTriangulation();
        log.AppendLine($"NavMesh horneado en {sw.Elapsed.TotalSeconds:F1}s");
        log.AppendLine($"navMeshData={(surface.navMeshData ? surface.navMeshData.name : "NULL")}");
        log.AppendLine($"geometria resultante: {tri.vertices.Length} vertices / {tri.indices.Length / 3} triangulos");

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        AssetDatabase.SaveAssets();
        log.AppendLine("escena guardada con el NavMesh");
        return log.ToString();
    }

    // ==================================================================== 3
    public static string SpawnUnits()
    {
        var log = new StringBuilder();
        var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        var terrain = Object.FindAnyObjectByType<Terrain>();
        var layerGO = GameObject.Find(RootName);
        if (!terrain || !layerGO) return "ERROR: falta TacticalLayer o Terrain (ejecuta Place primero)";
        var root = layerGO.transform;

        var baseT = root.Find("Points/TP_BaseAliada");
        if (!baseT) return "ERROR: falta TP_BaseAliada";
        var basePos = baseT.position;

        var squads = Child(root, "Squads");
        var coalition = Child(squads, "Squad_Coalicion");
        var ascended = Child(squads, "Enemies_Ascendidos");

        // ---------- Escuadron de la Coalicion en la base ----------
        int spawned = 0;
        for (int i = 0; i < Heroes.Length; i++)
        {
            var p = Ring(basePos, 3.2f, i, Heroes.Length, terrain);
            var go = SpawnUnit(coalition, "Heroes", Heroes[i], p, 0f);
            if (go) { go.name = "Hero_" + i.ToString("00"); spawned++; }
            else log.AppendLine("falta prefab " + Heroes[i]);
        }
        for (int i = 0; i < Allies.Length; i++)
        {
            var p = Ring(basePos, 5.4f, i, Allies.Length, terrain);
            var go = SpawnUnit(coalition, "Allies", Allies[i], p, 0f);
            if (go) { go.name = "Ally_" + i.ToString("00"); spawned++; }
            else log.AppendLine("falta prefab " + Allies[i]);
        }
        log.AppendLine($"coalicion desplegada en la base: {spawned} unidades");

        // ---------- Guarniciones en los inhibidores ----------
        string[,] garrisons =
        {
            { "Enemy_BlazonGuardian", "Enemy_SkeletonSoldier" },
            { "Enemy_BlazonGuardian", "Enemy_SkeletonSoldier" },
            { "Enemy_AscendedPraetorian", "Enemy_SkeletonSoldier" }
        };

        int enemies = 0;
        for (int o = 0; o < 3; o++)
        {
            var tp = root.Find($"Points/TP_Inhibidor_{o + 1:00}");
            if (!tp) continue;
            var group = Child(ascended, $"Garrison_Inhibidor_{o + 1:00}");
            for (int i = 0; i < garrisons.GetLength(1); i++)
            {
                var p = Ring(tp.position, 4f, i, garrisons.GetLength(1), terrain);
                var go = SpawnUnit(group, "Enemies", garrisons[o, i], p, 180f);
                if (!go) continue;
                go.name = $"Ascendido_{o + 1:00}_{garrisons[o, i].Replace("Enemy_", "")}";
                SetGuard(go, 120f);
                enemies++;
            }
        }

        // ---------- Patrullas ----------
        var routeA = root.Find("PatrolRoutes/Route_A_Inhibidores");
        var routeB = root.Find("PatrolRoutes/Route_B_Emboscada");
        // Las rutas se autoran en Place (antes del horneado), asi que se proyectan aqui, con el NavMesh ya listo.
        SnapRoute(routeA);
        SnapRoute(routeB);
        var patrols = Child(ascended, "Patrols");
        enemies += DeployPatrol(patrols, routeA, "Patrol_A", new[] { "Enemy_SkeletonSoldier", "Enemy_SkeletonSoldier" }, terrain);
        enemies += DeployPatrol(patrols, routeB, "Patrol_B", new[] { "Enemy_BlazonGuardian", "Enemy_SkeletonSoldier" }, terrain);

        log.AppendLine($"guarniciones desplegadas en 3 inhibidores + 2 rutas de patrulla: {enemies} enemigos");

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        log.AppendLine("escena guardada con las unidades");
        return log.ToString();
    }

    // ---------------------------------------------------------------- utils
    static int DeployPatrol(Transform parent, Transform route, string name, string[] prefabs, Terrain terrain)
    {
        if (!route) return 0;
        var group = Child(parent, name);
        int n = 0;
        for (int i = 0; i < prefabs.Length; i++)
        {
            var start = route.childCount > 0 ? route.GetChild(0).position : route.position;
            var p = SnapToNavMesh(Ring(start, 2.6f, i, prefabs.Length, terrain));
            var go = SpawnUnit(group, "Enemies", prefabs[i], p, 180f);
            if (!go) continue;
            go.name = $"{name}_{prefabs[i].Replace("Enemy_", "")}_{i + 1:00}";
            AssignPatrol(go, route, 110f);
            n++;
        }
        return n;
    }

    static void SetGuard(GameObject unit, float visionAngle)
    {
        var patrol = unit.GetComponent<InterventionWars.Units.EnemyPatrol>();
        if (!patrol) patrol = unit.AddComponent<InterventionWars.Units.EnemyPatrol>();
        var so = new SerializedObject(patrol);
        so.FindProperty("waypoints").arraySize = 0;
        so.FindProperty("visionAngle").floatValue = visionAngle;
        so.FindProperty("reinforcementRadius").floatValue = 35f;
        so.ApplyModifiedPropertiesWithoutUndo();
    }

    static void AssignPatrol(GameObject unit, Transform route, float visionAngle)
    {
        var patrol = unit.GetComponent<InterventionWars.Units.EnemyPatrol>();
        if (!patrol) patrol = unit.AddComponent<InterventionWars.Units.EnemyPatrol>();
        var so = new SerializedObject(patrol);
        var wps = so.FindProperty("waypoints");
        wps.arraySize = route.childCount;
        for (int i = 0; i < route.childCount; i++)
            wps.GetArrayElementAtIndex(i).objectReferenceValue = route.GetChild(i);
        so.FindProperty("visionAngle").floatValue = visionAngle;
        so.FindProperty("waypointWait").floatValue = 2.5f;
        so.FindProperty("reinforcementRadius").floatValue = 30f;
        so.ApplyModifiedPropertiesWithoutUndo();
    }

    static GameObject SpawnUnit(Transform parent, string folder, string prefabName, Vector3 pos, float yaw)
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/Prefabs/{folder}/{prefabName}.prefab");
        if (!prefab) return null;
        var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
        go.transform.SetParent(parent, false);
        go.transform.position = pos;
        go.transform.rotation = Quaternion.Euler(0f, yaw, 0f);
        return go;
    }

    static Vector3 Ring(Vector3 center, float radius, int index, int count, Terrain terrain)
    {
        float ang = index * Mathf.PI * 2f / Mathf.Max(1, count) + Mathf.PI * 0.25f;
        var p = center + new Vector3(Mathf.Cos(ang) * radius, 0f, Mathf.Sin(ang) * radius);
        p.y = GroundY(terrain, p) + 0.4f;
        return p;
    }

    static Vector3 SnapToNavMesh(Vector3 p, float radius = 8f)
    {
        return NavMesh.SamplePosition(p, out NavMeshHit hit, radius, NavMesh.AllAreas)
            ? hit.position + Vector3.up * 0.1f
            : p;
    }

    /// <summary>Proyecta los waypoints de una ruta sobre el NavMesh horneado.</summary>
    static void SnapRoute(Transform route, float radius = 20f)
    {
        if (!route) return;
        for (int i = 0; i < route.childCount; i++)
        {
            var wp = route.GetChild(i);
            if (NavMesh.SamplePosition(wp.position, out NavMeshHit hit, radius, NavMesh.AllAreas))
                wp.position = hit.position + Vector3.up * 0.1f;
        }
    }

    static float GroundY(Terrain t, Vector3 world)
    {
        var tp = t.transform.position;
        var s = t.terrainData.size;
        float x = Mathf.Clamp(world.x, tp.x + 1f, tp.x + s.x - 1f);
        float z = Mathf.Clamp(world.z, tp.z + 1f, tp.z + s.z - 1f);
        return t.SampleHeight(new Vector3(x, 0f, z)) + tp.y;
    }

    static Transform MakeRoute(Transform parent, string name, Vector3 center, float radius, int count, Terrain terrain)
    {
        var root = new GameObject(name).transform;
        root.SetParent(parent, false);
        root.position = center;
        for (int i = 0; i < count; i++)
        {
            float ang = i * Mathf.PI * 2f / count + Mathf.PI * 0.15f;
            var p = center + new Vector3(Mathf.Cos(ang) * radius, 0f, Mathf.Sin(ang) * radius);
            p.y = GroundY(terrain, p);
            var wp = new GameObject("WP_" + i).transform;
            wp.SetParent(root, false);
            wp.position = p;
        }
        return root;
    }

    static int CountWaypoints(Transform route) => route ? route.childCount : 0;

    static TacticalPoint MakePoint(Transform parent, string name, Vector3 pos, string label, TacticalPointCategory category)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.position = pos;
        var tp = go.AddComponent<TacticalPoint>();
        var so = new SerializedObject(tp);
        so.FindProperty("label").stringValue = label;
        so.FindProperty("category").enumValueIndex = (int)category;
        so.ApplyModifiedPropertiesWithoutUndo();
        return tp;
    }

    static void MakeFogZone(Transform parent, string name, Vector3 center, Vector3 size)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.position = center;
        var box = go.AddComponent<BoxCollider>();
        box.isTrigger = true;
        box.center = Vector3.zero;
        box.size = size;
        var zone = go.AddComponent<FogAndStealthZone>();
        var so = new SerializedObject(zone);
        so.FindProperty("detectionMultiplier").floatValue = 0.35f;
        so.ApplyModifiedPropertiesWithoutUndo();
    }

    static List<Cell> BuildCells(Terrain terrain)
    {
        var data = terrain.terrainData;
        var counts = new int[GridX, GridZ];
        foreach (var ti in data.treeInstances)
        {
            int bx = Mathf.Clamp(Mathf.FloorToInt(ti.position.x * GridX), 0, GridX - 1);
            int bz = Mathf.Clamp(Mathf.FloorToInt(ti.position.z * GridZ), 0, GridZ - 1);
            counts[bx, bz]++;
        }

        var list = new List<Cell>(GridX * GridZ);
        var tp = terrain.transform.position;
        var s = data.size;
        for (int z = 0; z < GridZ; z++)
        {
            for (int x = 0; x < GridX; x++)
            {
                float u = (x + 0.5f) / GridX;
                float v = (z + 0.5f) / GridZ;
                float h = data.GetInterpolatedHeight(u, v);
                list.Add(new Cell
                {
                    u = u,
                    v = v,
                    slope = data.GetSteepness(u, v),
                    elev = s.y > 0f ? h / s.y : 0f,
                    trees = counts[x, z],
                    world = new Vector3(tp.x + u * s.x, tp.y + h, tp.z + v * s.z)
                });
            }
        }
        return list;
    }

    static Transform Child(Transform parent, string name)
    {
        var existing = parent.Find(name);
        if (existing) Object.DestroyImmediate(existing.gameObject);
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        return go.transform;
    }

    static void SetGameObjectArray(SerializedProperty prop, string folder, string[] names)
    {
        prop.arraySize = names.Length;
        for (int i = 0; i < names.Length; i++)
            prop.GetArrayElementAtIndex(i).objectReferenceValue =
                AssetDatabase.LoadAssetAtPath<GameObject>(folder + names[i] + ".prefab");
    }
}

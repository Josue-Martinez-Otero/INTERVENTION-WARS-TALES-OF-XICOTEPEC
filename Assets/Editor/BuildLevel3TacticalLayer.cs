using System.Collections.Generic;
using System.Text;
using InterventionWars.CameraControl;
using InterventionWars.DebugTools;
using InterventionWars.Environment;
using InterventionWars.Units;
using Unity.AI.Navigation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;

// Capa tactica del Nivel 3: camara RTS, puntos tacticos, unidades, cupula del bastion y
// MapDebugPanel, sobre la geografia real del Cerro de la Ceiba.
//
// La base aliada se situa en la terraza oeste (cota 1163), el camino sube 2060 m hasta la
// meseta del bastion (cota 1439) y la cima real del cerro (1481) queda como punto Boss.
// Todas las posiciones se proyectan al NavMesh ya horneado.
public static class BuildLevel3TacticalLayer
{
    const string HeroesPath = "Assets/Prefabs/Heroes/";
    const string AlliesPath = "Assets/Prefabs/Allies/";
    const string EnemiesPath = "Assets/Prefabs/Enemies/";
    const string PanelPath = "Assets/Prefabs/UI/Debug/MapDebugPanel.prefab";
    const string DomeMatPath = "Assets/Materials/Environment/M_Cupula_Bastion.mat";

    static readonly string[] HeroPrefabs = { "Hero_MateoGris", "Hero_ValeriaCerbero", "Hero_DiegoGaleon" };
    static readonly string[] AllyPrefabs = { "Ally_DonRamiro", "Ally_DraSofia", "Ally_DronChispas" };
    static readonly string[] EnemyPrefabs = { "Enemy_SkeletonSoldier", "Enemy_BlazonGuardian", "Enemy_AscendedPraetorian" };

    // puntos tacticos (x, z de mundo; la Y se proyecta al terreno y al NavMesh)
    static readonly (string name, string label, TacticalPointCategory cat, float x, float z)[] Points =
    {
        ("TP_BaseAliada",      "Base Aliada - Terraza Oeste",           TacticalPointCategory.AlliedBase, -769f,  261f),
        ("TP_TrochaTerraza",   "Trocha - Terraza Oeste Norte",          TacticalPointCategory.Objective,  -830f,  700f),
        ("TP_TrochaGiro",      "Trocha - Giro al Este",                  TacticalPointCategory.Objective,  -620f,  960f),
        ("TP_TrochaFranja",    "Trocha - Franja Norte",                  TacticalPointCategory.Objective,   -40f,  880f),
        ("TP_FaldaBastion",    "Falda del Bastion - Rampa Final",        TacticalPointCategory.Objective,   330f,  900f),
        ("TP_MesetaBastion",   "Meseta del Bastion - Arena del Jefe",    TacticalPointCategory.Objective,   595f,  968f),
        ("TP_CimaCeiba",       "Cima del Cerro de la Ceiba",             TacticalPointCategory.Boss,        840f, 1137f),
        ("TP_SpawnAscendidos", "Spawn Los Ascendidos - Estribo Este",    TacticalPointCategory.Spawn,       790f, 1060f),
    };

    const float MesaX = 595f, MesaZ = 968f;

    public static string Execute()
    {
        var log = new StringBuilder();
        var terrain = Terrain.activeTerrain;
        if (!terrain) return "no hay Terrain activo";
        log.AppendLine("escena: " + EditorSceneManager.GetActiveScene().path);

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
        var bastionRoot = new GameObject("Bastion").transform; bastionRoot.SetParent(layerGO.transform, false);

        // ------------------------------------------------------------ 1. camara RTS
        var camGO = GameObject.Find("Main Camera");
        if (!camGO) return "no encuentro Main Camera";
        var cam = camGO.GetComponent<Camera>();

        // Apertura: la meseta del bastion desde el suroeste, con el macizo del NE al fondo.
        Vector3 baseGround = Ground(-769f, 261f);
        Vector3 openingFocus = Ground(MesaX, MesaZ);
        const float yaw = 45f, pitch = 52f, distance = 700f;
        Vector3 forward = Quaternion.Euler(pitch, yaw, 0f) * Vector3.forward;
        camGO.transform.SetPositionAndRotation(openingFocus - forward * distance, Quaternion.Euler(pitch, yaw, 0f));
        log.AppendLine($"camara de apertura: pos={camGO.transform.position} rot={camGO.transform.eulerAngles} fov={(cam ? cam.fieldOfView : 0f)}");

        var rts = camGO.GetComponent<RTSCameraController>() ?? camGO.AddComponent<RTSCameraController>();
        var camSo = new SerializedObject(rts);
        SetFloat(camSo, "minDistance", 20f);
        SetFloat(camSo, "maxDistance", 900f);          // mapa de 1.798 x 2.334 m
        SetFloat(camSo, "zoomStep", 0.12f);
        SetFloat(camSo, "minPitch", 22f);
        SetFloat(camSo, "maxPitch", 80f);
        SetFloat(camSo, "panSpeed", 110f);
        SetFloat(camSo, "panReferenceDistance", 80f);
        SetFloat(camSo, "edgeScrollPixels", 12f);
        SetFloat(camSo, "rotationSpeed", 90f);
        SetFloat(camSo, "dragRotationSpeed", 4.5f);
        SetFloat(camSo, "smoothTime", 0.12f);
        var terrainProp = camSo.FindProperty("terrain");
        if (terrainProp != null) terrainProp.objectReferenceValue = terrain;
        SetFloat(camSo, "terrainMargin", 12f);
        SetFloat(camSo, "minHeightAboveGround", 6f);
        camSo.ApplyModifiedPropertiesWithoutUndo();
        log.AppendLine($"RTSCameraController en Main Camera (terrain={terrain.name}, maxDistance 900)");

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

        // Ruta A: la terraza oeste, entre la base y el giro del camino.
        var routeA = MakeRoute("Ruta_A_Terraza", (-800f, 380f), (-812f, 570f), (-795f, 760f));
        // Ruta B: el anillo de la meseta del bastion.
        var routeB = MakeRoute("Ruta_B_Bastion", (520f, 990f), (610f, 1035f), (665f, 960f));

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

        // Destacamento que custodia la arena del jefe, en la meseta.
        Vector3 mesa = Snap(Ground(MesaX, MesaZ), "destacamento meseta");
        for (int i = 0; i < EnemyPrefabs.Length; i++)
        {
            var p = Snap(Ring(mesa, i, EnemyPrefabs.Length, 9f), $"Ascendido_01_{EnemyPrefabs[i]}");
            if (Spawn(EnemiesPath + EnemyPrefabs[i] + ".prefab", $"Ascendido_01_{EnemyPrefabs[i]}", p, 200f, enemiesRoot)) spawned++;
        }

        // Destacamento en la cima real del cerro.
        Vector3 summit = Snap(Ground(840f, 1137f), "destacamento cima");
        for (int i = 0; i < EnemyPrefabs.Length; i++)
        {
            var p = Snap(Ring(summit, i, EnemyPrefabs.Length, 3f), $"Ascendido_02_{EnemyPrefabs[i]}");
            if (Spawn(EnemiesPath + EnemyPrefabs[i] + ".prefab", $"Ascendido_02_{EnemyPrefabs[i]}", p, 200f, enemiesRoot)) spawned++;
        }

        void AddPatrol(string label, Transform route, string[] prefabs, Vector3 start, float yawDeg)
        {
            var waypoints = new List<Transform>();
            foreach (Transform t in route) waypoints.Add(t);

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
                  Ground(-800f, 380f), 27f);
        AddPatrol("Patrol_B", routeB, new[] { "Enemy_SkeletonSoldier", "Enemy_SkeletonSoldier" },
                  Ground(520f, 990f), 250f);

        // ------------------------------------------------------------ 5. cupula energetica del bastion
        var dome = BuildDome(mesa, 58f, 26f);
        if (dome) { dome.transform.SetParent(bastionRoot, false); log.AppendLine($"cupula energetica en {dome.transform.position} (radio 58 m, alto 26 m)"); }

        // ------------------------------------------------------------ 6. MapDebugPanel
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

        log.AppendLine($"unidades colocadas: {spawned}");

        // ------------------------------------------------------------ 7. guardar
        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        EditorSceneManager.SaveScene(EditorSceneManager.GetActiveScene());
        log.AppendLine("escena guardada");
        return log.ToString();
    }

    // --- cupula: hemisferio generado, material URP transparente ---
    static GameObject BuildDome(Vector3 center, float radius, float height)
    {
        const int rings = 10, segs = 28;
        var verts = new List<Vector3>();
        var normals = new List<Vector3>();
        var tris = new List<int>();

        for (int r = 0; r <= rings; r++)
        {
            float phi = Mathf.PI * 0.5f * r / rings;
            float cy = Mathf.Cos(phi), sy = Mathf.Sin(phi);
            for (int s = 0; s <= segs; s++)
            {
                float theta = Mathf.PI * 2f * s / segs;
                var dir = new Vector3(Mathf.Cos(theta) * sy, cy, Mathf.Sin(theta) * sy);
                verts.Add(new Vector3(dir.x * radius, dir.y * height, dir.z * radius));
                normals.Add(dir);
            }
        }
        for (int r = 0; r < rings; r++)
            for (int s = 0; s < segs; s++)
            {
                int i0 = r * (segs + 1) + s, i1 = i0 + 1, i2 = i0 + segs + 1, i3 = i2 + 1;
                tris.AddRange(new[] { i0, i2, i1, i1, i2, i3 });
            }

        var mesh = new Mesh { name = "Malla_Cupula_Bastion" };
        mesh.SetVertices(verts);
        mesh.SetNormals(normals);
        mesh.SetTriangles(tris, 0);
        mesh.RecalculateBounds();

        var go = new GameObject("CupulaEnergetica");
        go.transform.position = center;
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        var mr = go.AddComponent<MeshRenderer>();

        var shader = Shader.Find("Universal Render Pipeline/Lit");
        if (shader)
        {
            var mat = AssetDatabase.LoadAssetAtPath<Material>(DomeMatPath);
            if (!mat)
            {
                mat = new Material(shader) { name = "M_Cupula_Bastion" };
                mat.SetFloat("_Surface", 1f);              // transparente
                mat.SetFloat("_Blend", 0f);                // alpha
                mat.SetFloat("_ZWrite", 0f);
                mat.SetOverrideTag("RenderType", "Transparent");
                mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                mat.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
                mat.SetColor("_BaseColor", new Color(0.35f, 0.85f, 1f, 0.16f));
                mat.SetColor("_EmissionColor", new Color(0.20f, 0.60f, 0.85f) * 0.6f);
                mat.EnableKeyword("_EMISSION");
                mat.SetFloat("_Smoothness", 0.9f);
                AssetDatabase.CreateAsset(mat, DomeMatPath);
            }
            mr.sharedMaterial = mat;
        }
        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        mr.receiveShadows = false;

        // la cupula es decorativa: nunca debe horne arse como obstaculo del NavMesh
        var mod = go.AddComponent<NavMeshModifier>();
        var mso = new SerializedObject(mod);
        var ignore = mso.FindProperty("m_IgnoreFromBuild");
        if (ignore != null) { ignore.boolValue = true; mso.ApplyModifiedPropertiesWithoutUndo(); }
        return go;
    }

    static void SetFloat(SerializedObject so, string field, float value)
    {
        var p = so.FindProperty(field);
        if (p != null) p.floatValue = value;
    }
}

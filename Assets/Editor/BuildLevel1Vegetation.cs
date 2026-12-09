using System.Collections.Generic;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// PARTE 2 del Nivel 1: vegetacion. Mueve los modelos generados a Models/Environment,
// crea los prefabs de arbol, los registra como TreePrototypes del terreno y siembra
// ~4000 instancias por ladera (pendiente < 30 grados, claros por ruido, oyamel arriba).
public static class BuildLevel1Vegetation
{
    const string ScenePath = "Assets/Scenes/Level1_FogForest.unity";

    class Species
    {
        public string name;          // nombre base
        public string generatedDir;  // carpeta en Generated_Models
        public string modelPath;     // ruta final del fbx
        public float height;         // altura objetivo en metros
        public float minElev;        // franja de altitud normalizada donde aparece
        public float maxElev;
        public float weight;         // peso relativo dentro de su franja
    }

    static readonly Species[] SpeciesList =
    {
        new Species { name = "Tree_Pine",   generatedDir = "Pine_LowPoly",   modelPath = "Assets/Models/Environment/Pine_LowPoly/Pine_LowPoly.fbx",
                      height = 16f, minElev = 0.00f, maxElev = 0.72f, weight = 1.0f },
        new Species { name = "Tree_Oyamel", generatedDir = "Oyamel_LowPoly", modelPath = "Assets/Models/Environment/Oyamel_LowPoly/Oyamel_LowPoly.fbx",
                      height = 22f, minElev = 0.30f, maxElev = 1.00f, weight = 1.0f },
    };

    const float Spacing = 11f;        // metros entre candidatos (rejilla con jitter)
    const float MaxSlope = 32f;       // no se siembra en roca
    const float MinElev = 0.04f;      // deja el fondo del valle despejado
    const float DensityCut = 0.26f;   // umbral de ruido -> claros
    const int Seed = 20261207;

    public static string Execute()
    {
        var log = new StringBuilder();
        EnsureFolder("Assets/Models/Environment");
        EnsureFolder("Assets/Prefabs/Environment");

        // --- 1. mover los modelos generados ---
        foreach (var s in SpeciesList)
            if (AssetDatabase.IsValidFolder("Assets/Generated_Models/" + s.generatedDir))
            {
                string dst = "Assets/Models/Environment/" + s.generatedDir;
                var err = AssetDatabase.MoveAsset("Assets/Generated_Models/" + s.generatedDir, dst);
                log.AppendLine(err == "" ? $"movido {s.generatedDir} -> {dst}" : "no se pudo mover: " + err);
            }

        // --- 2. prefabs --- malla cocida con MeshFilter/MeshRenderer en la RAIZ:
        //     el sistema de arboles del terreno ignora los prefabs cuyo renderer cuelga de un hijo.
        var prefabs = RebuildTreePrefabsBaked.BuildPrefabs(log);

        // material a doble cara: si no, la copa desaparece vista desde abajo
        int doubleSided = 0;
        foreach (var p in prefabs)
        {
            if (!p) continue;
            foreach (var r in p.GetComponentsInChildren<Renderer>())
                foreach (var m in r.sharedMaterials)
                {
                    if (!m || !m.HasProperty("_Cull")) continue;
                    m.SetFloat("_Cull", 0f);
                    EditorUtility.SetDirty(m);
                    doubleSided++;
                }
        }
        if (doubleSided > 0) log.AppendLine($"{doubleSided} material(es) a doble cara");

        // --- 3. sembrar sobre el terreno ---
        var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        var terrain = Object.FindAnyObjectByType<Terrain>();
        if (!terrain) return log.AppendLine("no hay Terrain en " + ScenePath).ToString();
        var data = terrain.terrainData;

        var protos = new List<TreePrototype>();
        foreach (var p in prefabs)
            if (p) protos.Add(new TreePrototype { prefab = p, bendFactor = 0.2f });
        if (protos.Count == 0) return log.AppendLine("sin prefabs validos").ToString();
        data.treePrototypes = protos.ToArray();

        var rnd = new System.Random(Seed);
        float Rnd() => (float)rnd.NextDouble();

        var instances = new List<TreeInstance>();
        int cols = Mathf.Max(1, Mathf.CeilToInt(data.size.x / Spacing));
        int rows = Mathf.Max(1, Mathf.CeilToInt(data.size.z / Spacing));
        int rejectedSlope = 0, rejectedValley = 0, rejectedDensity = 0;

        for (int cz = 0; cz < rows; cz++)
            for (int cx = 0; cx < cols; cx++)
            {
                float u = Mathf.Clamp01((cx + Rnd()) / cols);
                float v = Mathf.Clamp01((cz + Rnd()) / rows);
                if (u < 0.01f || u > 0.99f || v < 0.01f || v > 0.99f) continue;

                float slope = data.GetSteepness(u, v);
                if (slope > MaxSlope) { rejectedSlope++; continue; }

                float elev = data.GetInterpolatedHeight(u, v) / data.size.y;
                if (elev < MinElev) { rejectedValley++; continue; }

                float density = Mathf.PerlinNoise(u * 6.5f + 11.3f, v * 6.5f + 7.7f) * 0.75f
                              + Mathf.PerlinNoise(u * 19f, v * 19f) * 0.25f;
                if (density < DensityCut) { rejectedDensity++; continue; }

                // elige especie segun altitud, ponderada
                int idx = 0;
                float best = -1f;
                for (int i = 0; i < protos.Count; i++)
                {
                    var s = SpeciesList[i];
                    if (elev < s.minElev || elev > s.maxElev) continue;
                    float w = s.weight * Rnd();
                    if (w > best) { best = w; idx = i; }
                }

                instances.Add(new TreeInstance
                {
                    position = new Vector3(u, elev, v),
                    prototypeIndex = idx,
                    rotation = Rnd() * Mathf.PI * 2f,
                    widthScale = Mathf.Lerp(0.8f, 1.25f, Rnd()),
                    heightScale = Mathf.Lerp(0.75f, 1.35f, Rnd()),
                    color = Color.white,
                    lightmapColor = Color.white
                });
            }

        data.SetTreeInstances(instances.ToArray(), true);
        terrain.drawTreesAndFoliage = true;
        EditorUtility.SetDirty(data);

        int pine = 0, oyamel = 0;
        foreach (var t in instances) if (t.prototypeIndex == 0) pine++; else oyamel++;
        log.AppendLine($"sembrados {instances.Count:N0} arboles ({pine:N0} pino, {oyamel:N0} oyamel) en {data.size.x:F0}x{data.size.z:F0} m");
        log.AppendLine($"descartes: pendiente>{MaxSlope} {rejectedSlope:N0} | valle<{MinElev} {rejectedValley:N0} | claros {rejectedDensity:N0}");
        log.AppendLine($"densidad ~{instances.Count / (data.size.x * data.size.z / 10000f):F0} arboles por hectarea");

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        log.AppendLine("escena guardada");

        if (SceneView.lastActiveSceneView)
        {
            SceneView.lastActiveSceneView.LookAt(new Vector3(0f, 120f, 0f), Quaternion.Euler(38f, 30f, 0f), 400f);
            SceneView.lastActiveSceneView.Repaint();
        }
        return log.ToString();
    }

    static Bounds RenderBounds(GameObject go)
    {
        var rs = go.GetComponentsInChildren<Renderer>();
        if (rs.Length == 0) return new Bounds(Vector3.zero, Vector3.one);
        var b = rs[0].bounds;
        for (int i = 1; i < rs.Length; i++) b.Encapsulate(rs[i].bounds);
        return b;
    }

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
}

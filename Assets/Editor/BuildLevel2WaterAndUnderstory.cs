using System.Collections.Generic;
using System.Text;
using Unity.AI.Navigation;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

// Cierra el Nivel 2 como escenario jugable: vaso de la presa de Necaxa (nivel fijo de
// 880 m, no percentil automatico) con doble bloqueo de navegacion, y vegetacion de
// cuenca (pino, oyamel, sub-bosque y rocas) como prototipos de arbol del Terrain.
//
// Eleccion del nivel de agua, medida sobre el DEM 75x18 de la capa de Necaxa:
//   nivel 870 -> 4.5 ha, no toca el borde E     nivel 880 -> 6.5 ha, toca N y E, deja
//   nivel 875 -> 5.6 ha, no toca el borde E     franja seca de ~65 m al sur (el paso)
//   nivel 890 -> 8.8 ha, TOCA tambien el sur  -> corta el mapa en dos, se descarta
public static class BuildLevel2WaterAndUnderstory
{
    const string WaterName = "Agua_Presa_Necaxa";
    const string VolumeName = "Volumen_NoCaminable_Agua";
    const string WaterMeshPath = "Assets/Models/Environment/Water_Level2.asset";
    const string WaterMatPath = "Assets/Materials/Environment/M_Water_Level2.mat";
    const string PinePrefabPath = "Assets/Prefabs/Environment/Tree_Pine.prefab";
    const string OyamelPrefabPath = "Assets/Prefabs/Environment/Tree_Oyamel.prefab";
    const string BushPrefabPath = "Assets/Prefabs/Environment/Bush_Understory.prefab";
    const string RockPrefabPath = "Assets/Prefabs/Environment/Rock_Outcrop.prefab";

    // cota del vaso (metros sobre el nivel del mar) y base del DEM
    const double WaterElevM = 880.0;
    const double BaseElevM = 846.81305;

    const int PineCount = 2400;
    const int OyamelCount = 1600;
    const int BushCount = 900;
    const int RockCount = 400;

    public static string Execute()
    {
        var log = new StringBuilder();

        var terrains = Object.FindObjectsByType<Terrain>(FindObjectsSortMode.None);
        if (terrains.Length == 0) return "no hay Terrain en la escena";
        var terrain = terrains[0];
        var data = terrain.terrainData;
        if (!data) return "el Terrain no tiene TerrainData";

        int res = data.heightmapResolution;
        var heights = data.GetHeights(0, 0, res, res);
        Vector3 tPos = terrain.transform.position;

        EnsureFolder("Assets/Models/Environment");
        EnsureFolder("Assets/Materials/Environment");

        // ------------------------------------------------------------ 1. nivel de agua fijo
        float levelNorm = (float)((WaterElevM - BaseElevM) / data.size.y);
        int step = 3;
        int cells = res <= 1 ? 0 : (res - 1) / step;
        var coarse = new float[cells, cells];
        for (int y = 0; y < cells; y++)
            for (int x = 0; x < cells; x++)
                coarse[y, x] = heights[y * step, x * step];

        var region = LargestComponent(coarse, cells, levelNorm);
        if (region.Count == 0) return $"ninguna cuenca por debajo de {WaterElevM:F0} m";

        float waterY = tPos.y + levelNorm * data.size.y;
        float cellW = data.size.x / (res - 1) * step;
        float cellH = data.size.z / (res - 1) * step;
        float area = region.Count * cellW * cellH;
        log.AppendLine($"agua: cota={WaterElevM:F0}m (worldY={waterY:F1}) celdas={region.Count} " +
                       $"area~{area:F0} m2 ({area / 10000f:F1} ha, celda {cellW:F1}x{cellH:F1} m)");

        // ------------------------------------------------------------ 2. malla del agua
        var verts = new List<Vector3>(region.Count * 4);
        var uvs = new List<Vector2>(region.Count * 4);
        var tris = new List<int>(region.Count * 6);
        foreach (var c in region)
        {
            float x0 = (float)(c.x * step) / (res - 1) * data.size.x;
            float x1 = (float)((c.x + 1) * step) / (res - 1) * data.size.x;
            float z0 = (float)(c.y * step) / (res - 1) * data.size.z;
            float z1 = (float)((c.y + 1) * step) / (res - 1) * data.size.z;
            float y = levelNorm * data.size.y;
            int v0 = verts.Count;
            verts.Add(new Vector3(x0, y, z0));
            verts.Add(new Vector3(x0, y, z1));
            verts.Add(new Vector3(x1, y, z1));
            verts.Add(new Vector3(x1, y, z0));
            uvs.Add(new Vector2(0, 0)); uvs.Add(new Vector2(0, 1));
            uvs.Add(new Vector2(1, 1)); uvs.Add(new Vector2(1, 0));
            tris.Add(v0); tris.Add(v0 + 1); tris.Add(v0 + 2);
            tris.Add(v0); tris.Add(v0 + 2); tris.Add(v0 + 3);
        }

        var waterMesh = new Mesh { name = "Water_Level2" };
        waterMesh.SetVertices(verts);
        waterMesh.SetUVs(0, uvs);
        waterMesh.SetTriangles(tris, 0);
        waterMesh.RecalculateNormals();
        waterMesh.RecalculateBounds();
        SaveMesh(waterMesh, WaterMeshPath);
        log.AppendLine($"malla de agua: {verts.Count} verts / {tris.Count / 3} tris -> {WaterMeshPath}");

        var waterMat = EnsureWaterMaterial(WaterMatPath, new Color(0.07f, 0.19f, 0.21f, 0.75f), 0.94f);
        var waterGo = RecreateObject(WaterName, tPos, waterMesh, waterMat);
        waterGo.transform.SetParent(null);
        var waterMod = waterGo.AddComponent<NavMeshModifier>();
        waterMod.overrideArea = true;
        waterMod.area = 1; // Not Walkable
        log.AppendLine($"agua instanciada en {waterGo.transform.position} con NavMeshModifier(area=NotWalkable)");

        // ------------------------------------------------------------ 3. volumen no caminable
        // El vaso toca los bordes N y E del mapa, asi que su caja es ajustada en esos lados:
        // el unico lado libre es el borde sur, que queda fuera de la caja y sigue siendo el paso.
        Bounds wb = waterMesh.bounds;
        var volGo = RecreateObject(VolumeName, Vector3.zero, null, null);
        volGo.transform.position = tPos + wb.center;
        var vol = volGo.AddComponent<NavMeshModifierVolume>();
        vol.area = 1;
        vol.center = Vector3.zero;
        vol.size = new Vector3(wb.size.x, wb.size.y + 90f, wb.size.z);
        log.AppendLine($"volumen no caminable: centro={volGo.transform.position} size=({vol.size.x:F0},{vol.size.y:F0},{vol.size.z:F0})");

        // ------------------------------------------------------------ 4. vegetacion de cuenca
        var pinePrefab = AssetDatabase.LoadAssetAtPath<GameObject>(PinePrefabPath);
        var oyamelPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(OyamelPrefabPath);
        var bushPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(BushPrefabPath);
        var rockPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(RockPrefabPath);
        if (!pinePrefab || !oyamelPrefab || !bushPrefab || !rockPrefab)
            return "faltan prefabs de vegetacion en Assets/Prefabs/Environment";

        int pineIndex = EnsureTreePrototype(data, pinePrefab, 0.35f);
        int oyamelIndex = EnsureTreePrototype(data, oyamelPrefab, 0.28f);
        int bushIndex = EnsureTreePrototype(data, bushPrefab, 0.12f);
        int rockIndex = EnsureTreePrototype(data, rockPrefab, 0.02f);
        log.AppendLine($"prototipos: pine=#{pineIndex} oyamel=#{oyamelIndex} bush=#{bushIndex} " +
                       $"rock=#{rockIndex} total={data.treePrototypes.Length}");

        var instances = new List<TreeInstance>(data.treeInstanceCount);
        foreach (var ti in data.treeInstances) instances.Add(ti);
        int before = instances.Count;

        var rnd = new System.Random(4077);
        int pines = 0, oyameles = 0, bushes = 0, rocks = 0, attempts = 0;
        while ((pines < PineCount || oyameles < OyamelCount || bushes < BushCount || rocks < RockCount)
               && attempts < 80000)
        {
            attempts++;
            float nx = 0.02f + (float)rnd.NextDouble() * 0.96f;
            float nz = 0.02f + (float)rnd.NextDouble() * 0.96f;
            float hWorld = tPos.y + data.GetInterpolatedHeight(nx, nz);
            if (hWorld < waterY + 2.5f) continue;          // ni en el vaso ni en la orilla inmediata
            float steep = data.GetSteepness(nx, nz);        // 0 plano .. 1 vertical

            double r = rnd.NextDouble();
            int proto;
            if (steep > 0.35f && rocks < RockCount && r < 0.55) proto = rockIndex;
            else if (hWorld < waterY + 90f && bushes < BushCount && r < 0.75) proto = bushIndex;
            else if (pines < PineCount && (r < 0.62 || oyameles >= OyamelCount)) proto = pineIndex;
            else if (oyameles < OyamelCount) proto = oyamelIndex;
            else if (pines < PineCount) proto = pineIndex;
            else if (bushes < BushCount) proto = bushIndex;
            else if (rocks < RockCount) proto = rockIndex;
            else break;

            if (proto == rockIndex && steep < 0.18f) continue;        // rocas solo en pendiente
            if (proto == bushIndex && steep > 0.55f) continue;        // el sub-bosque no agarra en pared
            if ((proto == pineIndex || proto == oyamelIndex) && steep > 0.62f) continue;

            var ti = new TreeInstance
            {
                position = new Vector3(nx, 0f, nz),
                prototypeIndex = proto,
                widthScale = 0.75f + (float)rnd.NextDouble() * 0.7f,
                heightScale = 0.75f + (float)rnd.NextDouble() * 0.85f,
                rotation = (float)rnd.NextDouble() * Mathf.PI * 2f,
                color = Color.white,
                lightmapColor = Color.white
            };
            instances.Add(ti);
            if (proto == pineIndex) pines++;
            else if (proto == oyamelIndex) oyameles++;
            else if (proto == bushIndex) bushes++;
            else rocks++;
        }

        data.SetTreeInstances(instances.ToArray(), true);
        log.AppendLine($"instancias: {before} -> {instances.Count} (pino={pines}, oyamel={oyameles}, " +
                       $"sub-bosque={bushes}, rocas={rocks}, intentos={attempts})");

        // ------------------------------------------------------------ 5. rendimiento
        terrain.drawInstanced = true;
        terrain.treeBillboardDistance = 700f;
        terrain.treeMaximumFullLODCount = 500;
        terrain.treeCrossFadeLength = 40f;
        terrain.treeDistance = 2500f;
        log.AppendLine($"rendimiento: drawInstanced={terrain.drawInstanced} treeMaxFullLOD={terrain.treeMaximumFullLODCount} " +
                       $"billboardDist={terrain.treeBillboardDistance:F0} fade={terrain.treeCrossFadeLength:F0} " +
                       $"treeDistance={terrain.treeDistance:F0}");

        // ------------------------------------------------------------ 6. NavMesh
        var surfaces = Object.FindObjectsByType<NavMeshSurface>(FindObjectsSortMode.None);
        foreach (var s in surfaces)
        {
            s.BuildNavMesh();
            log.AppendLine($"NavMesh rehorneado por [{s.name}]");
        }

        UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(
            UnityEditor.SceneManagement.EditorSceneManager.GetActiveScene());
        UnityEditor.SceneManagement.EditorSceneManager.SaveScene(
            UnityEditor.SceneManagement.EditorSceneManager.GetActiveScene());
        log.AppendLine("escena guardada");
        return log.ToString();
    }

    // ---------------------------------------------------------------- utilidades

    private static List<Vector2Int> LargestComponent(float[,] h, int n, float threshold)
    {
        var seen = new bool[n, n];
        var best = new List<Vector2Int>();
        var stack = new Stack<Vector2Int>();
        for (int y0 = 0; y0 < n; y0++)
            for (int x0 = 0; x0 < n; x0++)
            {
                if (seen[y0, x0] || h[y0, x0] >= threshold) continue;
                var comp = new List<Vector2Int>();
                stack.Clear();
                stack.Push(new Vector2Int(x0, y0));
                seen[y0, x0] = true;
                while (stack.Count > 0)
                {
                    var c = stack.Pop();
                    comp.Add(c);
                    Try(c.x + 1, c.y); Try(c.x - 1, c.y);
                    Try(c.x, c.y + 1); Try(c.x, c.y - 1);
                }
                if (comp.Count > best.Count) best = comp;
            }
        return best;

        void Try(int x, int y)
        {
            if (x < 0 || y < 0 || x >= n || y >= n) return;
            if (seen[y, x] || h[y, x] >= threshold) return;
            seen[y, x] = true;
            stack.Push(new Vector2Int(x, y));
        }
    }

    private static void EnsureFolder(string path)
    {
        if (AssetDatabase.IsValidFolder(path)) return;
        string parent = System.IO.Path.GetDirectoryName(path).Replace('\\', '/');
        string leaf = System.IO.Path.GetFileName(path);
        if (!AssetDatabase.IsValidFolder(parent)) EnsureFolder(parent);
        AssetDatabase.CreateFolder(parent, leaf);
    }

    private static void SaveMesh(Mesh mesh, string path)
    {
        var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
        if (existing)
        {
            existing.Clear();
            existing.SetVertices(new List<Vector3>(mesh.vertices));
            existing.SetUVs(0, new List<Vector2>(mesh.uv));
            existing.SetTriangles(mesh.triangles, 0);
            existing.RecalculateNormals();
            existing.RecalculateBounds();
            EditorUtility.SetDirty(existing);
        }
        else AssetDatabase.CreateAsset(mesh, path);
        AssetDatabase.SaveAssets();
    }

    private static Material EnsureWaterMaterial(string path, Color color, float smoothness)
    {
        var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (!mat)
        {
            var shader = Shader.Find("Universal Render Pipeline/Lit");
            if (!shader) shader = Shader.Find("Standard");
            mat = new Material(shader);
            AssetDatabase.CreateAsset(mat, path);
        }
        mat.color = color;
        if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", color);
        if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", smoothness);
        if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", 0.15f);
        if (mat.HasProperty("_Surface")) mat.SetFloat("_Surface", 1f);            // Transparent
        if (mat.HasProperty("_Blend")) mat.SetFloat("_Blend", 0f);                // Alpha
        if (mat.HasProperty("_SrcBlend")) mat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
        if (mat.HasProperty("_DstBlend")) mat.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
        if (mat.HasProperty("_ZWrite")) mat.SetFloat("_ZWrite", 0f);
        mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        mat.SetOverrideTag("RenderType", "Transparent");
        mat.renderQueue = (int)RenderQueue.Transparent;
        EditorUtility.SetDirty(mat);
        return mat;
    }

    private static GameObject RecreateObject(string name, Vector3 position, Mesh mesh, Material mat)
    {
        var found = GameObject.Find(name);
        if (found) Object.DestroyImmediate(found);

        var go = new GameObject(name);
        go.transform.position = position;
        if (mesh)
        {
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = true;
        }
        return go;
    }

    private static int EnsureTreePrototype(TerrainData data, GameObject prefab, float bend)
    {
        var protos = new List<TreePrototype>(data.treePrototypes);
        for (int i = 0; i < protos.Count; i++)
            if (protos[i].prefab == prefab) return i;

        protos.Add(new TreePrototype { prefab = prefab, bendFactor = bend });
        data.treePrototypes = protos.ToArray();
        return protos.Count - 1;
    }
}

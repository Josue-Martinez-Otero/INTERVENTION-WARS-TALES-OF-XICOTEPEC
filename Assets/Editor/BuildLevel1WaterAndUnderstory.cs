using System.Collections.Generic;
using System.Text;
using Unity.AI.Navigation;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

// Cierra el Nivel 1 como escenario completo: cuerpo de agua en el barranco (con volumen
// no caminable), sub-bosque y rocas como prototipos de arbol del Terrain (instanciados)
// y render instanciado para los 6.616 arboles existentes.
public static class BuildLevel1WaterAndUnderstory
{
    const string WaterName = "Agua_Barranco_Neblinas";
    const string VolumeName = "Volumen_NoCaminable_Agua";
    const string WaterMeshPath = "Assets/Models/Environment/Water_Level1.asset";
    const string BushMeshPath = "Assets/Models/Environment/Bush_Understory.asset";
    const string RockMeshPath = "Assets/Models/Environment/Rock_Outcrop.asset";
    const string WaterMatPath = "Assets/Materials/Environment/M_Water_Level1.mat";
    const string BushMatPath = "Assets/Materials/Environment/M_Bush_Understory.mat";
    const string RockMatPath = "Assets/Materials/Environment/M_Rock_Outcrop.mat";
    const string BushPrefabPath = "Assets/Prefabs/Environment/Bush_Understory.prefab";
    const string RockPrefabPath = "Assets/Prefabs/Environment/Rock_Outcrop.prefab";

    const int BushCount = 1800;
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
        EnsureFolder("Assets/Prefabs/Environment");

        // ------------------------------------------------------------ 1. nivel de agua
        int step = 3;
        int cells = res <= 1 ? 0 : (res - 1) / step;
        var coarse = new float[cells, cells];
        var flat = new List<float>(cells * cells);
        for (int y = 0; y < cells; y++)
            for (int x = 0; x < cells; x++)
            {
                float v = heights[y * step, x * step];
                coarse[y, x] = v;
                flat.Add(v);
            }
        flat.Sort();

        List<Vector2Int> region = null;
        float levelNorm = flat[flat.Count / 2];
        float[] candidates = { 0.04f, 0.06f, 0.08f, 0.10f, 0.13f, 0.16f, 0.20f, 0.25f };
        foreach (float pct in candidates)
        {
            int idx = Mathf.Clamp(Mathf.RoundToInt(flat.Count * pct), 0, flat.Count - 1);
            float test = flat[idx];
            var comp = LargestComponent(coarse, cells, test);
            if (comp.Count >= 240)
            {
                levelNorm = test;
                region = comp;
                break;
            }
            if (region == null || comp.Count > region.Count) { levelNorm = test; region = comp; }
        }
        if (region == null || region.Count == 0) return "no encontre una cuenca bajo ningun umbral";

        float waterY = tPos.y + levelNorm * data.size.y;
        float cellW = data.size.x / (res - 1) * step;
        float cellH = data.size.z / (res - 1) * step;
        float area = region.Count * cellW * cellH;
        log.AppendLine($"agua: nivel={waterY:F1}m celdas={region.Count} area~{area:F0} m2 (celda {cellW:F1}x{cellH:F1} m)");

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

        var waterMesh = new Mesh { name = "Water_Level1" };
        waterMesh.SetVertices(verts);
        waterMesh.SetUVs(0, uvs);
        waterMesh.SetTriangles(tris, 0);
        waterMesh.RecalculateNormals();
        waterMesh.RecalculateBounds();
        EnsureFolder("Assets/Models/Environment");
        SaveMesh(waterMesh, WaterMeshPath);
        log.AppendLine($"malla de agua: {verts.Count} verts / {tris.Count / 3} tris guardada en {WaterMeshPath}");

        var waterMat = EnsureWaterMaterial();
        var waterGo = RecreateObject(WaterName, tPos, waterMesh, waterMat);
        waterGo.transform.SetParent(null);
        var waterMod = waterGo.AddComponent<NavMeshModifier>();
        waterMod.overrideArea = true;
        waterMod.area = 1; // Not Walkable
        log.AppendLine($"agua instanciada en {waterGo.transform.position} con NavMeshModifier(area=NotWalkable)");

        // ------------------------------------------------------------ 3. volumen no caminable
        Bounds wb = waterMesh.bounds;
        var volGo = RecreateObject(VolumeName, Vector3.zero, null, null);
        volGo.transform.position = tPos + wb.center;
        var vol = volGo.AddComponent<NavMeshModifierVolume>();
        vol.area = 1;
        vol.center = Vector3.zero;
        vol.size = new Vector3(wb.size.x, wb.size.y + 140f, wb.size.z);
        log.AppendLine($"volumen no caminable: size=({vol.size.x:F0},{vol.size.y:F0},{vol.size.z:F0})");

        // ------------------------------------------------------------ 4. sub-bosque y rocas
        EnsureFolder("Assets/Materials/Environment");
        EnsureFolder("Assets/Prefabs/Environment");

        var bushMesh = BuildClumpMesh("Bush_Understory", 3, 0.45f, 0.72f, 4242);
        SaveMesh(bushMesh, BushMeshPath);
        var bushMat = EnsureLitMaterial(BushMatPath, new Color(0.13f, 0.26f, 0.11f), 0.08f);
        var bushPrefab = EnsurePrefab(BushPrefabPath, bushMesh, bushMat, "Bush_Understory");

        var rockMesh = BuildClumpMesh("Rock_Outcrop", 1, 0.55f, 0.62f, 1717);
        SaveMesh(rockMesh, RockMeshPath);
        var rockMat = EnsureLitMaterial(RockMatPath, new Color(0.33f, 0.32f, 0.30f), 0.22f);
        var rockPrefab = EnsurePrefab(RockPrefabPath, rockMesh, rockMat, "Rock_Outcrop");

        int bushIndex = EnsureTreePrototype(data, bushPrefab, 0.12f);
        int rockIndex = EnsureTreePrototype(data, rockPrefab, 0.02f);
        log.AppendLine($"prototipos de arbol: bush=#{bushIndex} rock=#{rockIndex} total={data.treePrototypes.Length}");

        var extras = new HashSet<int> { bushIndex, rockIndex };
        var instances = new List<TreeInstance>(data.treeInstanceCount);
        foreach (var ti in data.treeInstances)
            if (!extras.Contains(ti.prototypeIndex)) instances.Add(ti);
        int before = data.treeInstanceCount;
        var rnd = new System.Random(2026);
        int bushes = 0, rocks = 0;
        int attempts = 0;
        while ((bushes < BushCount || rocks < RockCount) && attempts < 40000)
        {
            attempts++;
            float nx = 0.03f + (float)rnd.NextDouble() * 0.94f;
            float nz = 0.03f + (float)rnd.NextDouble() * 0.94f;
            float hWorld = tPos.y + data.GetInterpolatedHeight(nx, nz);
            if (hWorld < waterY + 2.5f) continue;              // fuera del agua
            float steep = data.GetSteepness(nx, nz);            // 0 plano .. 1 vertical

            bool wantBush = bushes < BushCount;
            bool wantRock = rocks < RockCount;
            int proto;
            if (wantRock && steep > 0.30f && (rnd.NextDouble() < 0.45 || !wantBush)) proto = rockIndex;
            else if (wantBush) proto = bushIndex;
            else if (wantRock) proto = rockIndex;
            else break;

            if (proto == rockIndex && steep < 0.18f) continue;  // rocas en pendiente

            var ti = new TreeInstance
            {
                position = new Vector3(nx, 0f, nz),
                prototypeIndex = proto,
                widthScale = proto == rockIndex ? 0.7f + (float)rnd.NextDouble() * 0.9f
                                                : 0.8f + (float)rnd.NextDouble() * 0.8f,
                heightScale = proto == rockIndex ? 0.7f + (float)rnd.NextDouble() * 0.7f
                                                 : 0.8f + (float)rnd.NextDouble() * 0.9f,
                rotation = (float)rnd.NextDouble() * Mathf.PI * 2f,
                color = Color.white,
                lightmapColor = Color.white
            };
            instances.Add(ti);
            if (proto == rockIndex) rocks++; else bushes++;
        }

        data.SetTreeInstances(instances.ToArray(), true);
        log.AppendLine($"instancias: {before} -> {instances.Count} (sub-bosque={bushes}, rocas={rocks}, intentos={attempts})");

        // ------------------------------------------------------------ 5. rendimiento
        terrain.drawInstanced = true;
        terrain.treeBillboardDistance = 650f;
        terrain.treeMaximumFullLODCount = 500;
        terrain.treeCrossFadeLength = 40f;
        terrain.treeDistance = 2500f;
        log.AppendLine($"rendimiento: drawInstanced={terrain.drawInstanced} treeMaxFullLOD={terrain.treeMaximumFullLODCount} " +
                       $"billboardDist={terrain.treeBillboardDistance:F0} fade={terrain.treeCrossFadeLength:F0} treeDistance={terrain.treeDistance:F0}");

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
        List<Vector2Int> best = new List<Vector2Int>();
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

    private static Mesh BuildClumpMesh(string name, int blobs, float roughness, float flatten, int seed)
    {
        var verts = new List<Vector3>();
        var tris = new List<int>();
        var rnd = new System.Random(seed);
        for (int b = 0; b < blobs; b++)
        {
            Vector3 offset = blobs == 1
                ? Vector3.zero
                : new Vector3(((float)rnd.NextDouble() - 0.5f) * 0.9f, ((float)rnd.NextDouble() - 0.5f) * 0.35f,
                              ((float)rnd.NextDouble() - 0.5f) * 0.9f);
            float blobScale = blobs == 1 ? 1f : 0.72f + (float)rnd.NextDouble() * 0.45f;
            AddIcosahedron(verts, tris, offset, blobScale, roughness, flatten, rnd);
        }

        var mesh = new Mesh { name = name };
        mesh.SetVertices(verts);
        mesh.SetTriangles(tris, 0);
        var uv = new Vector2[verts.Count];
        for (int i = 0; i < verts.Count; i++)
            uv[i] = new Vector2(verts[i].x * 0.5f + 0.5f, verts[i].z * 0.5f + 0.5f);
        mesh.SetUVs(0, uv);
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        return mesh;
    }

    private static void AddIcosahedron(List<Vector3> verts, List<int> tris, Vector3 offset,
                                       float scale, float roughness, float flatten, System.Random rnd)
    {
        float t = (1f + Mathf.Sqrt(5f)) / 2f;
        var baseVerts = new[]
        {
            new Vector3(-1, t, 0), new Vector3(1, t, 0), new Vector3(-1, -t, 0), new Vector3(1, -t, 0),
            new Vector3(0, -1, t), new Vector3(0, 1, t), new Vector3(0, -1, -t), new Vector3(0, 1, -t),
            new Vector3(t, 0, -1), new Vector3(t, 0, 1), new Vector3(-t, 0, -1), new Vector3(-t, 0, 1)
        };
        var faces = new[]
        {
            0, 11, 5, 0, 5, 1, 0, 1, 7, 0, 7, 10, 0, 10, 11,
            1, 5, 9, 5, 11, 4, 11, 10, 2, 10, 7, 6, 7, 1, 8,
            3, 9, 4, 3, 4, 2, 3, 2, 6, 3, 6, 8, 3, 8, 9,
            4, 9, 5, 2, 4, 11, 6, 2, 10, 8, 6, 7, 9, 8, 1
        };

        var deformed = new Vector3[baseVerts.Length];
        for (int i = 0; i < baseVerts.Length; i++)
        {
            Vector3 n = baseVerts[i].normalized;
            float d = 1f + ((float)rnd.NextDouble() - 0.5f) * roughness;
            deformed[i] = new Vector3(n.x * d * scale, n.y * d * scale * flatten, n.z * d * scale);
        }

        int start = verts.Count;
        foreach (int idx in faces)
        {
            verts.Add(deformed[idx] + offset);
            tris.Add(verts.Count - 1);
        }
        // normales planas: vertices sin compartir => RecalculateNormals da facetas
        if (start < 0) Debug.Log("noop");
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
        else
        {
            AssetDatabase.CreateAsset(mesh, path);
        }
        AssetDatabase.SaveAssets();
    }

    private static Material EnsureLitMaterial(string path, Color color, float smoothness)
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
        if (mat.HasProperty("_Glossiness")) mat.SetFloat("_Glossiness", smoothness);
        EditorUtility.SetDirty(mat);
        return mat;
    }

    private static Material EnsureWaterMaterial()
    {
        var mat = AssetDatabase.LoadAssetAtPath<Material>(WaterMatPath);
        if (!mat)
        {
            var shader = Shader.Find("Universal Render Pipeline/Lit");
            if (!shader) shader = Shader.Find("Standard");
            mat = new Material(shader);
            AssetDatabase.CreateAsset(mat, WaterMatPath);
        }
        var c = new Color(0.09f, 0.20f, 0.22f, 0.72f);
        mat.color = c;
        if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", c);
        if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", 0.92f);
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

    private static GameObject EnsurePrefab(string path, Mesh mesh, Material mat, string name)
    {
        var existing = AssetDatabase.LoadAssetAtPath<GameObject>(path);
        if (existing) return existing;

        var go = new GameObject(name);
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        var mr = go.AddComponent<MeshRenderer>();
        mr.sharedMaterial = mat;
        mr.shadowCastingMode = ShadowCastingMode.On;
        var prefab = PrefabUtility.SaveAsPrefabAsset(go, path);
        Object.DestroyImmediate(go);
        AssetDatabase.SaveAssets();
        return prefab;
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

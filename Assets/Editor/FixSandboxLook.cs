using System.Collections.Generic;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class FixSandboxLook
{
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

    static Texture2D MakeNoiseTexture(string name, Color a, Color b, float scale, int seed)
    {
        string path = "Assets/Textures/Terrain/" + name + ".asset";
        var existing = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        if (existing) return existing;

        const int size = 256;
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, true) { name = name, wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Trilinear };
        var px = new Color[size * size];
        var rnd = new System.Random(seed);
        float ox = (float)rnd.NextDouble() * 50f, oy = (float)rnd.NextDouble() * 50f;
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float n = Mathf.PerlinNoise(ox + x / (float)size * scale, oy + y / (float)size * scale);
                float n2 = Mathf.PerlinNoise(ox + x / (float)size * scale * 4f, oy + y / (float)size * scale * 4f) * 0.35f;
                px[y * size + x] = Color.Lerp(a, b, Mathf.Clamp01(n * 0.75f + n2));
            }
        tex.SetPixels(px);
        tex.Apply(true);
        AssetDatabase.CreateAsset(tex, path);
        return tex;
    }

    public static string Execute()
    {
        var log = new StringBuilder();
        EnsureFolder("Assets/Textures/Terrain");
        EnsureFolder("Assets/Materials/Terrain");

        var moss = MakeNoiseTexture("T_Moss_Sandbox", new Color(0.18f, 0.26f, 0.12f), new Color(0.34f, 0.42f, 0.20f), 6f, 1);
        var rock = MakeNoiseTexture("T_Rock_Sandbox", new Color(0.32f, 0.31f, 0.30f), new Color(0.48f, 0.47f, 0.45f), 9f, 2);

        TerrainLayer Layer(string name, Texture2D tex, float tiling)
        {
            string path = "Assets/Materials/Terrain/" + name + ".terrainlayer";
            var l = AssetDatabase.LoadAssetAtPath<TerrainLayer>(path);
            if (!l)
            {
                l = new TerrainLayer();
                AssetDatabase.CreateAsset(l, path);
            }
            l.diffuseTexture = tex;
            l.tileSize = new Vector2(tiling, tiling);
            l.metallic = 0f;
            l.smoothness = 0.1f;
            EditorUtility.SetDirty(l);
            return l;
        }

        var layerMoss = Layer("TL_Moss_Sandbox", moss, 24f);
        var layerRock = Layer("TL_Rock_Sandbox", rock, 18f);

        var scene = EditorSceneManager.OpenScene("Assets/Scenes/Sandbox_TestMap.unity", OpenSceneMode.Single);
        var terrain = Object.FindAnyObjectByType<Terrain>();
        if (!terrain) { log.AppendLine("no hay Terrain en la escena"); return log.ToString(); }

        var data = terrain.terrainData;
        data.terrainLayers = new[] { layerMoss, layerRock };

        int res = data.alphamapResolution;
        var maps = new float[res, res, 2];
        for (int y = 0; y < res; y++)
            for (int x = 0; x < res; x++)
            {
                float nx = x / (float)(res - 1), nz = y / (float)(res - 1);
                float slope = data.GetSteepness(nx, nz);
                float rockW = Mathf.SmoothStep(0f, 1f, (slope - 22f) / 18f);
                maps[y, x, 0] = 1f - rockW;
                maps[y, x, 1] = rockW;
            }
        data.SetAlphamaps(0, 0, maps);

        // Material de Mateo (revisar que el FBX traiga su textura)
        foreach (var r in Object.FindObjectsByType<Renderer>())
        {
            if (!r.name.Contains("output_unwrapped") && !r.name.Contains("tripo_node")) continue;
            var mats = new List<string>();
            foreach (var m in r.sharedMaterials) mats.Add(m ? $"{m.name}({m.shader.name})" : "NULL");
            if (r.GetComponentInParent<InterventionWars.Units.UnitStats>()?.DisplayName != null && r.name.Contains("output_unwrapped"))
                log.AppendLine("Mateo renderer mats: " + string.Join(", ", mats));
        }

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        AssetDatabase.SaveAssets();
        log.AppendLine("capas de terreno asignadas y escena guardada");
        return log.ToString();
    }
}

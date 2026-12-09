using System;
using System.IO;
using System.Text;
using Unity.AI.Navigation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;

// PARTE 1 del Nivel 3: terreno real de la ventana del Cerro de la Ceiba (DEM Copernicus).
// Fuente: rasters_COP310.tar.gz -> output_hh.tif (62x76 Float32, 1 arcsec, min 893.53040 /
// max 1500.64771, tiepoint -97.95833334 / 20.28750001) volcada por la herramienta GIS como
// xicotepec_nivel3_1025.raw (1025x1025 uint16 sin comprimir, misma ventana).
//
// Diferencias con los Niveles 1 y 2:
//  - La rejilla real es 62x76 (no 50x23 ni 75x18): celdas de 29.0 x 30.7 m.
//  - La ventana es 1 798 x 2 334 m, el mapa mas grande de los tres (desnivel 607 m).
//  - El builder es idempotente: si la escena ya existe reutiliza su terreno y solo
//    reescribe heightmap y splat, para no borrar el bastion ni la capa tactica.
public static class BuildLevel3Terrain
{
    const string RawName = "Level3_Ceiba_1025.raw";
    const string RawSource = @"C:\Users\jops_\Downloads\rasters_COP30\xicotepec_nivel3_1025.raw";
    const string ScenePath = "Assets/Scenes/Level3_CrestBastion.unity";
    const string PrevScenePath = "Assets/Scenes/Level2_HydroDam.unity";
    const string DataPath = "Assets/Data/Terrain/Level3_TerrainData.asset";
    const string MatPath = "Assets/Materials/Terrain/M_Terrain_Level3.mat";
    const string TerrainName = "Terrain_Level3_Ceiba";

    // --- DEM de la ventana del Cerro de la Ceiba ---
    const int RawRes = 1025;
    const int GridX = 62, GridY = 76;           // rejilla real de muestras (X x Y)
    const int Res = 1025;                        // 1.76 x 2.28 m por texel
    const double MinElev = 893.53040;            // STATISTICS_MINIMUM del tif fuente
    const double MaxElev = 1500.64771;           // STATISTICS_MAXIMUM
    const double Lon0 = -97.95833334444444, Lat0 = 20.28750001111111;   // ModelTiepoint
    const double DegPerPxX = 0.0002777777777777778, DegPerPxY = 0.0002777777777777778;

    public static string Execute()
    {
        var log = new StringBuilder();

        // --- 0. no perder nada de la escena abierta ---
        EditorSceneManager.SaveOpenScenes();

        // --- 1. copia del raw al proyecto ---
        string projectRoot = Path.GetDirectoryName(Application.dataPath);
        Directory.CreateDirectory(Path.Combine(projectRoot, "Heightmaps"));
        string rawPath = Path.Combine(projectRoot, "Heightmaps", RawName);
        if (!File.Exists(rawPath))
        {
            if (!File.Exists(RawSource)) return "no encuentro el .raw ni en el proyecto ni en " + RawSource;
            File.Copy(RawSource, rawPath, false);
            log.AppendLine("raw copiado al proyecto: Heightmaps/" + RawName);
        }
        else log.AppendLine("raw del proyecto: Heightmaps/" + RawName);

        // --- 2. extension en metros desde la georreferencia ---
        double latC = Lat0 - DegPerPxY * GridY * 0.5;
        double mPerDegLon = 111319.49 * Math.Cos(latC * Math.PI / 180.0);
        double mPerDegLat = 110574.0;
        float worldX = (float)(DegPerPxX * GridX * mPerDegLon);
        float worldZ = (float)(DegPerPxY * GridY * mPerDegLat);
        float relief = (float)(MaxElev - MinElev);
        var canonical = new Vector3(worldX, relief, worldZ);
        log.AppendLine($"extension real: {worldX:F0} x {worldZ:F0} m   desnivel {relief:F1} m   " +
                       $"celda {worldX / GridX:F1} x {worldZ / GridY:F1} m");

        // --- 3. rejilla real 62x76 muestreando el centro de bloque del raw ---
        var bytes = File.ReadAllBytes(rawPath);
        if (bytes.Length != RawRes * RawRes * 2) return $"tamano inesperado del raw: {bytes.Length}";
        var grid = new float[GridY, GridX];
        float gMin = 1f, gMax = 0f;
        for (int j = 0; j < GridY; j++)
            for (int i = 0; i < GridX; i++)
            {
                int px = Mathf.Clamp((int)((i + 0.5f) * RawRes / GridX), 0, RawRes - 1);
                int py = Mathf.Clamp((int)((j + 0.5f) * RawRes / GridY), 0, RawRes - 1);
                int o = (py * RawRes + px) * 2;
                float v = (ushort)(bytes[o] | (bytes[o + 1] << 8)) / 65535f;
                grid[j, i] = v;
                gMin = Mathf.Min(gMin, v); gMax = Mathf.Max(gMax, v);
            }
        log.AppendLine($"rejilla {GridX}x{GridY}: normalizado {gMin:F4} .. {gMax:F4}  ->  " +
                       $"{MinElev + gMin * relief:F1} .. {MinElev + gMax * relief:F1} m");

        // --- 4. heightmap por interpolacion bilineal (fila 0 = norte) ---
        float SampleGrid(float u, float v)
        {
            float fx = u * (GridX - 1);
            float fy = (1f - v) * (GridY - 1);
            int x0 = Mathf.Clamp((int)fx, 0, GridX - 2), y0 = Mathf.Clamp((int)fy, 0, GridY - 2);
            float tx = fx - x0, ty = fy - y0;
            float a = Mathf.Lerp(grid[y0, x0], grid[y0, x0 + 1], tx);
            float b = Mathf.Lerp(grid[y0 + 1, x0], grid[y0 + 1, x0 + 1], tx);
            return Mathf.Lerp(a, b, ty);
        }

        var heights = new float[Res, Res];
        for (int z = 0; z < Res; z++)
            for (int x = 0; x < Res; x++)
                heights[z, x] = SampleGrid(x / (float)(Res - 1), z / (float)(Res - 1));
        log.AppendLine($"heightmap {Res}x{Res} calculado ({Res * Res:N0} muestras)");

        // --- 5. TerrainData (reutilizado si ya existe) ---
        EnsureFolder("Assets/Scenes");
        EnsureFolder("Assets/Data/Terrain");
        EnsureFolder("Assets/Materials/Terrain");

        var data = AssetDatabase.LoadAssetAtPath<TerrainData>(DataPath);
        if (data) log.AppendLine("TerrainData existente reutilizado");
        else
        {
            data = new TerrainData();
            AssetDatabase.CreateAsset(data, DataPath);
            log.AppendLine("TerrainData creado");
        }
        data.heightmapResolution = Res;
        data.size = canonical;                 // reimponer SIEMPRE despues de la resolucion
        if (data.heightmapResolution != Res) data.heightmapResolution = Res;
        data.size = canonical;
        data.SetHeights(0, 0, heights);
        EditorUtility.SetDirty(data);
        log.AppendLine($"TerrainData: heightmap {data.heightmapResolution}  size {data.size}");

        // --- 6. escena: reutilizar la existente o crear una nueva ---
        Terrain terrain = null;
        Scene scene;
        bool existingScene = File.Exists(ScenePath);
        if (existingScene)
        {
            scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            foreach (var t in UnityEngine.Object.FindObjectsByType<Terrain>(FindObjectsSortMode.None))
                if (t.name == TerrainName) { terrain = t; break; }
            log.AppendLine(terrain ? "escena existente: terreno reutilizado"
                                   : "escena existente sin terreno: se crea uno nuevo");
        }
        else scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

        if (!terrain)
        {
            var terrainGO = Terrain.CreateTerrainGameObject(data);
            terrainGO.name = TerrainName;
            terrain = terrainGO.GetComponent<Terrain>();
        }
        terrain.terrainData = data;
        terrain.transform.position = new Vector3(-worldX * 0.5f, 0f, -worldZ * 0.5f);
        int groundLayer = LayerMask.NameToLayer("Ground");
        terrain.gameObject.layer = groundLayer >= 0 ? groundLayer : 0;

        var shader = Shader.Find("Universal Render Pipeline/Terrain/Lit");
        if (shader)
        {
            var mat = new Material(shader) { name = "M_Terrain_Level3" };
            AssetDatabase.DeleteAsset(MatPath);
            AssetDatabase.CreateAsset(mat, MatPath);
            terrain.materialTemplate = mat;
        }
        else log.AppendLine("aviso: no encontre URP Terrain/Lit");

        // --- 7. capas por pendiente (cresta alta: mas roca que en el bosque) ---
        var moss = AssetDatabase.LoadAssetAtPath<TerrainLayer>("Assets/Materials/Terrain/TL_Moss_Sandbox.terrainlayer");
        var rock = AssetDatabase.LoadAssetAtPath<TerrainLayer>("Assets/Materials/Terrain/TL_Rock_Sandbox.terrainlayer");
        if (moss && rock)
        {
            data.terrainLayers = new[] { moss, rock };
            int ares = data.alphamapResolution;
            var maps = new float[ares, ares, 2];
            float rockPct = 0f;
            for (int y = 0; y < ares; y++)
                for (int x = 0; x < ares; x++)
                {
                    float slope = data.GetSteepness(x / (float)(ares - 1), y / (float)(ares - 1));
                    float rockW = Mathf.SmoothStep(0f, 1f, (slope - 22f) / 18f);
                    if (rockW > 0.5f) rockPct++;
                    maps[y, x, 0] = 1f - rockW;
                    maps[y, x, 1] = rockW;
                }
            data.SetAlphamaps(0, 0, maps);
            log.AppendLine($"splat {ares}x{ares}: roca {rockPct * 100f / (ares * ares):F1}% del terreno");
        }
        else log.AppendLine("aviso: faltan TL_Moss_Sandbox / TL_Rock_Sandbox");

        // --- 8. luz de cresta alta: sol alto y aire limpio ---
        var sunGO = GameObject.Find("Sun");
        if (!sunGO) sunGO = new GameObject("Sun", typeof(Light));
        var sun = sunGO.GetComponent<Light>();
        if (!sun) sun = sunGO.AddComponent<Light>();
        sun.type = LightType.Directional;
        sun.color = new Color(0.92f, 0.93f, 0.96f);
        sun.intensity = 1.25f;
        sun.shadows = LightShadows.Soft;
        sunGO.transform.rotation = Quaternion.Euler(52f, -28f, 0f);

        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.ExponentialSquared;
        RenderSettings.fogDensity = 0.0016f;    // por encima del mar de niebla
        RenderSettings.fogColor = new Color(0.70f, 0.76f, 0.84f);
        RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Trilight;
        RenderSettings.ambientSkyColor = new Color(0.56f, 0.62f, 0.70f);
        RenderSettings.ambientEquatorColor = new Color(0.36f, 0.38f, 0.41f);
        RenderSettings.ambientGroundColor = new Color(0.16f, 0.16f, 0.17f);

        // --- 9. camara (la recoloca la capa tactica) ---
        var camGO = GameObject.Find("Main Camera");
        if (!camGO)
        {
            camGO = new GameObject("Main Camera", typeof(Camera), typeof(AudioListener));
            camGO.tag = "MainCamera";
        }
        var cam = camGO.GetComponent<Camera>();
        if (!cam) cam = camGO.AddComponent<Camera>();
        cam.fieldOfView = 50f;
        cam.farClipPlane = 4000f;
        cam.nearClipPlane = 0.3f;
        camGO.transform.position = new Vector3(0f, 520f, -900f);
        camGO.transform.LookAt(new Vector3(0f, 320f, 0f));

        // --- 10. NavMesh ---
        var surface = UnityEngine.Object.FindFirstObjectByType<NavMeshSurface>();
        if (!surface)
        {
            var navGO = new GameObject("NavMeshSurface");
            surface = navGO.AddComponent<NavMeshSurface>();
        }
        surface.collectObjects = CollectObjects.All;
        surface.useGeometry = NavMeshCollectGeometry.RenderMeshes;
        surface.layerMask = ~0;
        surface.BuildNavMesh();
        var bs = NavMesh.GetSettingsByID(surface.agentTypeID);
        log.AppendLine($"NavMesh horneado (agente r={bs.agentRadius} h={bs.agentHeight} slope={bs.agentSlope})");

        // --- 11. guardar + build settings (detras del Nivel 2) ---
        bool wasNew = !File.Exists(ScenePath);
        EditorSceneManager.SaveScene(scene, ScenePath);
        var scenes = new System.Collections.Generic.List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
        scenes.RemoveAll(s => s.path == ScenePath);
        int insertAt = scenes.FindIndex(s => s.path == PrevScenePath);
        insertAt = insertAt < 0 ? scenes.Count : insertAt + 1;
        scenes.Insert(insertAt, new EditorBuildSettingsScene(ScenePath, true));
        EditorBuildSettings.scenes = scenes.ToArray();
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        if (SceneView.lastActiveSceneView)
        {
            SceneView.lastActiveSceneView.LookAt(new Vector3(0f, 980f, 0f), Quaternion.Euler(42f, 24f, 0f), 2600f);
            SceneView.lastActiveSceneView.Repaint();
        }
        log.AppendLine((wasNew ? "escena creada: " : "escena actualizada: ") + ScenePath + $"  (build index {insertAt})");
        return log.ToString();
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

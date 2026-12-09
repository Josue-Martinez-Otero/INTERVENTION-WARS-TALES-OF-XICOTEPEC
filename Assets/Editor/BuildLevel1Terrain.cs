using System;
using System.IO;
using System.Text;
using Unity.AI.Navigation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;

// PARTE 1 del Nivel 1: terreno real de Pahuatlan / Honey desde el DEM Copernicus.
// Reconstruye la rejilla real (50x23) del .raw de 1025, la interpola a 513 y la
// escribe como Terrain con escala vertical en metros (739.29 .. 1131.14).
public static class BuildLevel1Terrain
{
    const string RawName = "Level1_Pahuatlan_1025.raw";
    const string RawSource = @"C:\Users\jops_\Downloads\rasters_COP30\xicotepec_1025.raw";
    const string ScenePath = "Assets/Scenes/Level1_FogForest.unity";
    const string DataPath = "Assets/Data/Terrain/Level1_TerrainData.asset";
    const string MatPath = "Assets/Materials/Terrain/M_Terrain_Level1.mat";

    // --- datos del DEM (medidos en los sondeos) ---
    const int RawRes = 1025;
    const int GridX = 50, GridY = 23;          // rejilla real de muestras
    const int Res = 513;                        // heightmap de Unity (2^n+1)
    const double MinElev = 739.29046630859;     // STATISTICS_MINIMUM
    const double MaxElev = 1131.1370849609;     // STATISTICS_MAXIMUM
    const double Lon0 = -98.14985435, Lat0 = 20.28124689;   // ModelTiepoint
    const double DegPerPxX = 1.35501355E-05, DegPerPxY = 6.233062331E-06; // ModelPixelScale

    public static string Execute()
    {
        var log = new StringBuilder();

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

        // --- 1. leer el .raw (16-bit little-endian) ---
        var bytes = File.ReadAllBytes(rawPath);
        if (bytes.Length != RawRes * RawRes * 2) return $"tamano inesperado: {bytes.Length}";
        var raw = new ushort[RawRes * RawRes];
        for (int i = 0; i < raw.Length; i++) raw[i] = (ushort)(bytes[i * 2] | (bytes[i * 2 + 1] << 8));

        // --- 2. reconstruir la rejilla real 50x23 muestreando el centro de cada bloque ---
        var grid = new float[GridY, GridX];
        float gMin = 1f, gMax = 0f;
        for (int j = 0; j < GridY; j++)
            for (int i = 0; i < GridX; i++)
            {
                int px = Mathf.Clamp((int)((i + 0.5f) * RawRes / GridX), 0, RawRes - 1);
                int py = Mathf.Clamp((int)((j + 0.5f) * RawRes / GridY), 0, RawRes - 1);
                float v = raw[py * RawRes + px] / 65535f;
                grid[j, i] = v;
                gMin = Mathf.Min(gMin, v); gMax = Mathf.Max(gMax, v);
            }
        log.AppendLine($"rejilla real {GridX}x{GridY}: normalizado {gMin:F4} .. {gMax:F4}  ->  " +
                       $"{MinElev + gMin * (MaxElev - MinElev):F1} .. {MinElev + gMax * (MaxElev - MinElev):F1} m");

        // --- 3. tamano en metros a partir de la georreferencia ---
        double latC = Lat0 - DegPerPxY * RawRes * 0.5;
        double mPerDegLon = 111319.49 * Math.Cos(latC * Math.PI / 180.0);
        double mPerDegLat = 110574.0;
        float worldX = (float)(DegPerPxX * RawRes * mPerDegLon);
        float worldZ = (float)(DegPerPxY * RawRes * mPerDegLat);
        float relief = (float)(MaxElev - MinElev);
        log.AppendLine($"extension real: {worldX:F0} x {worldZ:F0} m   desnivel {relief:F1} m   celda {worldX / GridX:F1} x {worldZ / GridY:F1} m");

        // --- 4. heightmap 513 por interpolacion bilineal de la rejilla (norte = +Z) ---
        float SampleGrid(float u, float v)
        {
            float fx = u * (GridX - 1);
            float fy = (1f - v) * (GridY - 1);     // la fila 0 de la rejilla es el norte
            int x0 = Mathf.Clamp((int)fx, 0, GridX - 2), y0 = Mathf.Clamp((int)fy, 0, GridY - 2);
            float tx = fx - x0, ty = fy - y0;
            float a = Mathf.Lerp(grid[y0, x0], grid[y0, x0 + 1], tx);
            float b = Mathf.Lerp(grid[y0 + 1, x0], grid[y0 + 1, x0 + 1], tx);
            return Mathf.Lerp(a, b, ty);
        }

        var data = new TerrainData { heightmapResolution = Res, size = new Vector3(worldX, relief, worldZ) };
        var heights = new float[Res, Res];
        for (int z = 0; z < Res; z++)
            for (int x = 0; x < Res; x++)
                heights[z, x] = SampleGrid(x / (float)(Res - 1), z / (float)(Res - 1));
        data.SetHeights(0, 0, heights);
        log.AppendLine($"heightmap {Res}x{Res} escrito  ({Res * Res:N0} muestras)");

        // --- 5. escena ---
        EnsureFolder("Assets/Scenes");
        EnsureFolder("Assets/Data/Terrain");
        EnsureFolder("Assets/Materials/Terrain");
        AssetDatabase.DeleteAsset(DataPath);
        AssetDatabase.CreateAsset(data, DataPath);

        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

        var terrainGO = Terrain.CreateTerrainGameObject(data);
        terrainGO.name = "Terrain_Level1_Pahuatlan";
        terrainGO.transform.position = new Vector3(-worldX * 0.5f, 0f, -worldZ * 0.5f);
        int groundLayer = LayerMask.NameToLayer("Ground");
        terrainGO.layer = groundLayer >= 0 ? groundLayer : 0;
        var terrain = terrainGO.GetComponent<Terrain>();

        var shader = Shader.Find("Universal Render Pipeline/Terrain/Lit");
        if (shader)
        {
            var mat = new Material(shader) { name = "M_Terrain_Level1" };
            AssetDatabase.DeleteAsset(MatPath);
            AssetDatabase.CreateAsset(mat, MatPath);
            terrain.materialTemplate = mat;
        }
        else log.AppendLine("aviso: no encontre URP Terrain/Lit");

        // --- 6. capas de terreno (reutiliza las del sandbox) por pendiente ---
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
                    float rockW = Mathf.SmoothStep(0f, 1f, (slope - 20f) / 18f);
                    if (rockW > 0.5f) rockPct++;
                    maps[y, x, 0] = 1f - rockW;
                    maps[y, x, 1] = rockW;
                }
            data.SetAlphamaps(0, 0, maps);
            log.AppendLine($"splat {ares}x{ares}: roca {rockPct * 100f / (ares * ares):F1}% del terreno");
        }
        else log.AppendLine("aviso: faltan TL_Moss_Sandbox / TL_Rock_Sandbox");

        // --- 7. luz y niebla de bosque nublado ---
        var sunGO = new GameObject("Sun", typeof(Light));
        var sun = sunGO.GetComponent<Light>();
        sun.type = LightType.Directional;
        sun.color = new Color(0.79f, 0.84f, 0.91f);
        sun.intensity = 1.1f;
        sun.shadows = LightShadows.Soft;
        sunGO.transform.rotation = Quaternion.Euler(35f, -40f, 0f);

        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.ExponentialSquared;
        RenderSettings.fogDensity = 0.0045f;   // visibilidad ~250 m, coherente con la escala de 1.4 km
        RenderSettings.fogColor = new Color(0.66f, 0.71f, 0.75f);
        RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Trilight;
        RenderSettings.ambientSkyColor = new Color(0.48f, 0.53f, 0.58f);
        RenderSettings.ambientEquatorColor = new Color(0.30f, 0.33f, 0.35f);
        RenderSettings.ambientGroundColor = new Color(0.12f, 0.14f, 0.13f);

        // --- 8. camara ---
        var camGO = new GameObject("Main Camera", typeof(Camera), typeof(AudioListener));
        camGO.tag = "MainCamera";
        var cam = camGO.GetComponent<Camera>();
        cam.fieldOfView = 50f;
        cam.farClipPlane = 3000f;
        cam.nearClipPlane = 0.3f;
        camGO.transform.position = new Vector3(0f, 420f, -430f);
        camGO.transform.LookAt(new Vector3(0f, 120f, 0f));

        // --- 9. NavMesh ---
        var navGO = new GameObject("NavMeshSurface");
        var surface = navGO.AddComponent<NavMeshSurface>();
        surface.collectObjects = CollectObjects.All;
        surface.useGeometry = NavMeshCollectGeometry.RenderMeshes;
        surface.layerMask = ~0;
        var bs = NavMesh.GetSettingsByID(surface.agentTypeID);
        surface.BuildNavMesh();
        log.AppendLine($"NavMesh horneado (agente r={bs.agentRadius} h={bs.agentHeight} slope={bs.agentSlope})");

        // --- 10. guardar + build settings ---
        EditorSceneManager.SaveScene(scene, ScenePath);
        var scenes = new System.Collections.Generic.List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
        if (!scenes.Exists(s => s.path == ScenePath))
        {
            scenes.Insert(0, new EditorBuildSettingsScene(ScenePath, true));
            EditorBuildSettings.scenes = scenes.ToArray();
        }
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        // encuadrar la vista de escena para la captura
        if (SceneView.lastActiveSceneView)
        {
            SceneView.lastActiveSceneView.LookAt(new Vector3(0f, 200f, 0f), Quaternion.Euler(42f, 25f, 0f), 950f);
            SceneView.lastActiveSceneView.Repaint();
        }
        log.AppendLine("escena guardada: " + ScenePath);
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

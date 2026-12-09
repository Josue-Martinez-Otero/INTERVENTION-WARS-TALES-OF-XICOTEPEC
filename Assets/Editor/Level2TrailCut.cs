using System.IO;
using System.Text;
using Unity.AI.Navigation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Modificacion del DEM del Nivel 2 (unico cambio al mapa real). El escallon entre el
// altiplano del oeste (1200-1330 m) y el vaso de la presa (este, 880-950 m) llega a 46-63
// grados, y el agente admite 45: el NavMesh corta el mapa en dos por nx ~ 0.70.
//
// Solucion: trocha en zigzag. Se rehace el heightmap desde el .raw (asi el paso es idempotente
// y revierte cualquier intento anterior) y se talla una polilinea de 4 tramos cuyo perfil baja
// de forma lineal por longitud de arco. Los taludes del corte quedan verticales a proposito:
// no son transitables, y lo unico que debe serlo es la cinta de la trocha.
//
// La traza esquiva el volumen no caminable del vaso (nx > 0.797 con nz > 0.123): siempre
// cruza ese limite con nz < 0.085, por la franja seca del borde sur.
public static class Level2TrailCut
{
    // --- fuente del DEM (identica a BuildLevel2Terrain) ---
    const string RawName = "Level2_Necaxa_1025.raw";
    const int RawRes = 1025;
    const int GridX = 75, GridY = 18;
    const int Res = 1025;      // 2.1 m por texel en X: una trocha estrecha no cabe a 513

    // --- traza de la trocha en coordenadas normalizadas (x, z); z = 0 es el borde sur ---
    static readonly Vector2[] Route =
    {
        new Vector2(0.585f, 0.050f),   // P0: altiplano, cota ~1275
        new Vector2(0.700f, 0.930f),   // P1: primer tramo en diagonal al norte
        new Vector2(0.722f, 0.930f),   // P2: horquilla
        new Vector2(0.780f, 0.080f),   // P3: segundo tramo en diagonal al sur
        new Vector2(0.845f, 0.050f)    // P4: entrada al vaso por la franja seca
    };

    const float CoreRadius = 18f;      // ancho de la cinta caminable (m)
    const float OuterRadius = 40f;     // hasta aqui llega el talud
    const double BaseElevM = 846.81305;
    const double WaterElevM = 880.0;
    const float DryMargin = 4f;        // la cinta nunca baja de cota de agua + 4 m

    public static string Execute()
    {
        var log = new StringBuilder();
        var terrain = Terrain.activeTerrain;
        if (!terrain) return "no hay Terrain activo";
        var data = terrain.terrainData;

        // --- escala canonica en metros, derivada de la georreferencia del .tif ---
        // No se lee del asset: cambiar heightmapResolution reescala size, y hay que poder
        // corregir un asset que ya quedo escalado al doble por ese motivo.
        const double Lat0 = 20.22041423875339;
        const double DegPerPxX = 2.032520325203252e-05, DegPerPxY = 4.8780487804878055e-06;
        const double TopElevM = 1338.86487;
        double latC = Lat0 - DegPerPxY * RawRes * 0.5;
        float canonX = (float)(DegPerPxX * RawRes * 111319.49 * Mathf.Cos((float)(latC * 0.017453292519943295)));
        float canonZ = (float)(DegPerPxY * RawRes * 110574.0);
        var canonical = new Vector3(canonX, (float)(TopElevM - BaseElevM), canonZ);

        if (data.heightmapResolution != Res) data.heightmapResolution = Res;
        if ((data.size - canonical).sqrMagnitude > 0.01f)
        {
            log.AppendLine($"size corregido: {data.size} -> {canonical}");
            data.size = canonical;
        }
        int res = data.heightmapResolution;
        Vector3 size = data.size;

        // ---------------------------------------------- 1. heightmap original desde el .raw
        string rawPath = Path.Combine(Path.GetDirectoryName(Application.dataPath), "Heightmaps", RawName);
        if (!File.Exists(rawPath)) return "no encuentro " + rawPath;
        var bytes = File.ReadAllBytes(rawPath);
        if (bytes.Length != RawRes * RawRes * 2) return "tamano inesperado del raw: " + bytes.Length;

        var grid = new float[GridY, GridX];
        for (int j = 0; j < GridY; j++)
            for (int i = 0; i < GridX; i++)
            {
                int px = Mathf.Clamp((int)((i + 0.5f) * RawRes / GridX), 0, RawRes - 1);
                int py = Mathf.Clamp((int)((j + 0.5f) * RawRes / GridY), 0, RawRes - 1);
                int o = (py * RawRes + px) * 2;
                grid[j, i] = (ushort)(bytes[o] | (bytes[o + 1] << 8)) / 65535f;
            }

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

        var heights = new float[res, res];
        for (int z = 0; z < res; z++)
            for (int x = 0; x < res; x++)
                heights[z, x] = SampleGrid(x / (float)(res - 1), z / (float)(res - 1));

        // ---------------------------------------------- 2. polilinea en metros de terreno
        var pts = new Vector2[Route.Length];
        for (int i = 0; i < Route.Length; i++)
            pts[i] = new Vector2(Route[i].x * size.x, Route[i].y * size.z);

        var cum = new float[Route.Length];
        for (int i = 1; i < Route.Length; i++)
            cum[i] = cum[i - 1] + Vector2.Distance(pts[i - 1], pts[i]);
        float totalLen = cum[cum.Length - 1];

        float hStart = heights[Mathf.RoundToInt(Route[0].y * (res - 1)), Mathf.RoundToInt(Route[0].x * (res - 1))];
        float hEnd = heights[Mathf.RoundToInt(Route[Route.Length - 1].y * (res - 1)),
                             Mathf.RoundToInt(Route[Route.Length - 1].x * (res - 1))];
        float minNorm = (float)((WaterElevM + DryMargin - BaseElevM) / size.y);
        hEnd = Mathf.Max(hEnd, minNorm);

        // ---------------------------------------------- 3. tallar la trocha
        float minX = float.MaxValue, maxX = float.MinValue, minZ = float.MaxValue, maxZ = float.MinValue;
        foreach (var p in pts)
        {
            minX = Mathf.Min(minX, p.x); maxX = Mathf.Max(maxX, p.x);
            minZ = Mathf.Min(minZ, p.y); maxZ = Mathf.Max(maxZ, p.y);
        }

        int x0 = Mathf.Max(0, Mathf.FloorToInt((minX - OuterRadius) / size.x * (res - 1)));
        int x1 = Mathf.Min(res - 1, Mathf.CeilToInt((maxX + OuterRadius) / size.x * (res - 1)));
        int z0 = Mathf.Max(0, Mathf.FloorToInt((minZ - OuterRadius) / size.z * (res - 1)));
        int z1 = Mathf.Min(res - 1, Mathf.CeilToInt((maxZ + OuterRadius) / size.z * (res - 1)));

        int touched = 0;
        float maxCut = 0f, maxFill = 0f;

        for (int z = z0; z <= z1; z++)
        {
            float wz = z / (float)(res - 1) * size.z;
            for (int x = x0; x <= x1; x++)
            {
                float wx = x / (float)(res - 1) * size.x;
                var p = new Vector2(wx, wz);

                float bestDist = float.MaxValue, bestAlong = 0f;
                for (int i = 1; i < pts.Length; i++)
                {
                    Vector2 a = pts[i - 1], b = pts[i];
                    Vector2 ab = b - a;
                    float len2 = ab.sqrMagnitude;
                    float t = len2 < 1e-4f ? 0f : Mathf.Clamp01(Vector2.Dot(p - a, ab) / len2);
                    Vector2 closest = a + ab * t;
                    float d = Vector2.Distance(p, closest);
                    if (d < bestDist) { bestDist = d; bestAlong = cum[i - 1] + Mathf.Sqrt(len2) * t; }
                }

                if (bestDist > OuterRadius) continue;

                float w = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(CoreRadius, OuterRadius, bestDist));
                if (w <= 0.002f) continue;

                float target = Mathf.Lerp(hStart, hEnd, bestAlong / totalLen);
                target = Mathf.Max(target, minNorm);

                float before = heights[z, x];
                heights[z, x] = Mathf.Lerp(before, target, w);
                float delta = (heights[z, x] - before) * size.y;
                if (Mathf.Abs(delta) > 0.05f) touched++;
                if (delta < 0f) maxCut = Mathf.Max(maxCut, -delta); else maxFill = Mathf.Max(maxFill, delta);
            }
        }

        data.SetHeights(0, 0, heights);
        EditorUtility.SetDirty(data);

        // ---------------------------------------------- 4. informe
        float drop = (hStart - hEnd) * size.y;
        float grade = Mathf.Atan(Mathf.Abs(drop) / totalLen) * Mathf.Rad2Deg;
        log.AppendLine($"trocha: {pts.Length} nodos, largo {totalLen:F0} m, " +
                       $"cota {BaseElevM + hStart * size.y:F0} -> {BaseElevM + hEnd * size.y:F0} m, " +
                       $"desnivel {drop:F0} m, pendiente media {grade:F1} grados");
        log.AppendLine($"cinta {CoreRadius:F0} m (talud hasta {OuterRadius:F0} m): muestras tocadas={touched} " +
                       $"corte max={maxCut:F0} m relleno max={maxFill:F0} m");

        // ---------------------------------------------- 5. rehornear y guardar
        foreach (var s in Object.FindObjectsByType<NavMeshSurface>(FindObjectsSortMode.None))
        {
            s.BuildNavMesh();
            log.AppendLine("NavMesh rehorneado por [" + s.name + "]");
        }

        var scene = EditorSceneManager.GetActiveScene();
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        log.AppendLine("escena guardada");
        return log.ToString();
    }
}

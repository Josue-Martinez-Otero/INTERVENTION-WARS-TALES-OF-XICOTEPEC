using System.IO;
using System.Text;
using Unity.AI.Navigation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// PARTE 2 del Nivel 3: la unica modificacion al DEM real es el camino que sube al bastion.
//
// A diferencia del Nivel 2, aqui NO se impone un perfil lineal por longitud de arco: el terreno
// real ya es transitable (99.4% por debajo de 45 grados), asi que un perfil recto entre la base
// (1163 m) y la meseta (1430 m) levantaria la terraza oeste hasta 90 m de relleno. En su lugar
// el perfil SIGUE el terreno: se muestrea la cota natural cada 4 m de traza, se suaviza con una
// media movil de 90 m y se limita la pendiente a 11 grados. El corte y el relleno quedan en pocos
// metros y la cinta nunca se convierte en un muro.
//
// Idempotente: rehace el heightmap desde el .raw en cada pasada.
public static class Level3Bastion
{
    const string RawName = "Level3_Ceiba_1025.raw";
    const int RawRes = 1025;
    const int GridX = 62, GridY = 76;
    const int Res = 1025;
    const double MinElev = 893.53040;
    const double MaxElev = 1500.64771;
    const double DegPerPxX = 0.0002777777777777778, DegPerPxY = 0.0002777777777777778;

    // --- traza del camino en coordenadas normalizadas (x oeste->este, z sur->norte) ---
    // Base en la terraza oeste, sube al norte por la misma cota y cruza la franja norte hacia
    // el macizo del NE por donde el terreno sube de forma continua hasta la meseta del bastion.
    public static readonly Vector2[] TrailRoute =
    {
        new Vector2(0.0724f, 0.6118f),   // P0  base aliada            mundo (-769,  261)  cota ~1163
        new Vector2(0.0440f, 0.7056f),   // P1                         mundo (-820,  480)
        new Vector2(0.0385f, 0.7999f),   // P2  terraza oeste           mundo (-830,  700)
        new Vector2(0.0607f, 0.8856f),   // P3                         mundo (-790,  900)
        new Vector2(0.1553f, 0.9113f),   // P4  giro al este            mundo (-620,  960)
        new Vector2(0.2609f, 0.8984f),   // P5                         mundo (-430,  930)
        new Vector2(0.3666f, 0.8856f),   // P6  franja norte            mundo (-240,  900)
        new Vector2(0.4778f, 0.8770f),   // P7                         mundo ( -40,  880)
        new Vector2(0.5834f, 0.8770f),   // P8                         mundo ( 150,  880)
        new Vector2(0.6835f, 0.8856f),   // P9  falda del macizo        mundo ( 330,  900)
        new Vector2(0.7669f, 0.8984f),   // P10 rampa final             mundo ( 480,  930)
        new Vector2(0.8308f, 0.9147f)    // P11 meseta del bastion      mundo ( 595,  968)  cota ~1432
    };

    const float CoreRadius = 18f;       // ancho de la cinta caminable
    const float OuterRadius = 42f;      // hasta aqui llega el talud
    const float SampleStep = 4f;        // resolucion del perfil por longitud de arco
    const float SmoothWindow = 45f;     // radio de la media movil del perfil
    const float MaxGradeDeg = 40f;      // red de seguridad: el terreno real llega a 37 grados

    // --- meseta del bastion (arena del jefe) ---
    static readonly Vector2 MesaUv = new Vector2(0.8308f, 0.9147f);
    const float MesaRadius = 58f;
    const float MesaApron = 110f;

    public static string Execute()
    {
        var log = new StringBuilder();
        var terrain = Terrain.activeTerrain;
        if (!terrain) return "no hay Terrain activo";

        // --- escala canonica (reimpuesta: cambiar heightmapResolution reescala size) ---
        const double Lat0 = 20.28750001111111;
        double latC = Lat0 - DegPerPxY * GridY * 0.5;
        float canonX = (float)(DegPerPxX * GridX * 111319.49 * System.Math.Cos(latC * System.Math.PI / 180.0));
        float canonZ = (float)(DegPerPxY * GridY * 110574.0);
        var canonical = new Vector3(canonX, (float)(MaxElev - MinElev), canonZ);

        var data = terrain.terrainData;
        if (data.heightmapResolution != Res) data.heightmapResolution = Res;
        if ((data.size - canonical).sqrMagnitude > 0.01f)
        {
            log.AppendLine($"size corregido: {data.size} -> {canonical}");
            data.size = canonical;
        }
        int res = data.heightmapResolution;
        Vector3 size = data.size;
        const double BaseElev = MinElev;
        float relief = size.y;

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
        var pts = new Vector2[TrailRoute.Length];
        for (int i = 0; i < TrailRoute.Length; i++)
            pts[i] = new Vector2(TrailRoute[i].x * size.x, TrailRoute[i].y * size.z);

        var cum = new float[TrailRoute.Length];
        for (int i = 1; i < TrailRoute.Length; i++)
            cum[i] = cum[i - 1] + Vector2.Distance(pts[i - 1], pts[i]);
        float totalLen = cum[cum.Length - 1];

        // posicion sobre la polilinea a una distancia de arco dada
        Vector2 PointAt(float s)
        {
            s = Mathf.Clamp(s, 0f, totalLen);
            for (int i = 1; i < pts.Length; i++)
            {
                if (s > cum[i]) continue;
                float seg = cum[i] - cum[i - 1];
                float t = seg < 1e-4f ? 0f : (s - cum[i - 1]) / seg;
                return Vector2.Lerp(pts[i - 1], pts[i], t);
            }
            return pts[pts.Length - 1];
        }

        // cota natural (en metros) en un punto del terreno
        float ElevAt(Vector2 p)
        {
            int x = Mathf.Clamp(Mathf.RoundToInt(p.x / size.x * (res - 1)), 0, res - 1);
            int z = Mathf.Clamp(Mathf.RoundToInt(p.y / size.z * (res - 1)), 0, res - 1);   // p.y es Z local, no la altura
            return (float)(BaseElev + heights[z, x] * relief);
        }

        // ---------------------------------------------- 3. perfil que sigue el terreno
        int n = Mathf.Max(2, Mathf.CeilToInt(totalLen / SampleStep) + 1);
        var prof = new float[n];
        for (int i = 0; i < n; i++) prof[i] = ElevAt(PointAt(i * totalLen / (n - 1)));
        var raw0 = (float[])prof.Clone();

        // media movil simetrica
        var smooth = new float[n];
        int win = Mathf.Max(1, Mathf.RoundToInt(SmoothWindow / SampleStep));
        for (int i = 0; i < n; i++)
        {
            float sum = 0f; int c = 0;
            for (int k = -win; k <= win; k++)
            {
                int j = Mathf.Clamp(i + k, 0, n - 1);
                sum += prof[j]; c++;
            }
            smooth[i] = sum / c;
        }

        // limite de pendiente: pasada hacia delante y hacia atras
        float maxRise = Mathf.Tan(MaxGradeDeg * Mathf.Deg2Rad) * (totalLen / (n - 1));
        for (int i = 1; i < n; i++) smooth[i] = Mathf.Clamp(smooth[i], smooth[i - 1] - maxRise, smooth[i - 1] + maxRise);
        for (int i = n - 2; i >= 0; i--) smooth[i] = Mathf.Clamp(smooth[i], smooth[i + 1] - maxRise, smooth[i + 1] + maxRise);

        float devMax = 0f;
        for (int i = 0; i < n; i++) devMax = Mathf.Max(devMax, Mathf.Abs(smooth[i] - raw0[i]));
        log.AppendLine($"perfil: {n} muestras cada {SampleStep:F0} m, desvio maximo del terreno natural {devMax:F1} m");
        log.AppendLine($"   diag prof[0]={raw0[0]:F1} prof[end]={raw0[n - 1]:F1}  smooth[0]={smooth[0]:F1} smooth[end]={smooth[n - 1]:F1}");
        var diag = new StringBuilder("   nodos: ");
        foreach (var rp in pts)
            diag.Append($"({rp.x - size.x * 0.5f:F0},{rp.y - size.z * 0.5f:F0})={ElevAt(rp):F0}  ");
        log.AppendLine(diag.ToString());

        // ---------------------------------------------- 4. cota de la meseta = final del perfil
        float mesaElev = smooth[n - 1];
        Vector2 mesaM = new Vector2(MesaUv.x * size.x, MesaUv.y * size.z);
        log.AppendLine($"camino: largo {totalLen:F0} m, cota {smooth[0]:F0} -> {mesaElev:F0} m, " +
                       $"pendiente media {Mathf.Atan(Mathf.Abs(smooth[n - 1] - smooth[0]) / totalLen) * Mathf.Rad2Deg:F1} grados");
        log.AppendLine($"meseta: centro mundo ({mesaM.x - size.x * 0.5f:F0}, {mesaM.y - size.z * 0.5f:F0}), " +
                       $"cota {mesaElev:F0} m, radio {MesaRadius:F0} m, talud hasta {MesaApron:F0} m");

        // ---------------------------------------------- 5. tallar camino y meseta
        float minX = float.MaxValue, maxX = float.MinValue, minZ = float.MaxValue, maxZ = float.MinValue;
        foreach (var p in pts)
        {
            minX = Mathf.Min(minX, p.x); maxX = Mathf.Max(maxX, p.x);
            minZ = Mathf.Min(minZ, p.y); maxZ = Mathf.Max(maxZ, p.y);
        }
        minX = Mathf.Min(minX, mesaM.x - MesaApron); maxX = Mathf.Max(maxX, mesaM.x + MesaApron);
        minZ = Mathf.Min(minZ, mesaM.y - MesaApron); maxZ = Mathf.Max(maxZ, mesaM.y + MesaApron);

        int tx0 = Mathf.Max(0, Mathf.FloorToInt((minX - OuterRadius) / size.x * (res - 1)));
        int tx1 = Mathf.Min(res - 1, Mathf.CeilToInt((maxX + OuterRadius) / size.x * (res - 1)));
        int tz0 = Mathf.Max(0, Mathf.FloorToInt((minZ - OuterRadius) / size.z * (res - 1)));
        int tz1 = Mathf.Min(res - 1, Mathf.CeilToInt((maxZ + OuterRadius) / size.z * (res - 1)));

        int touched = 0;
        float maxCut = 0f, maxFill = 0f;

        for (int z = tz0; z <= tz1; z++)
        {
            float wz = z / (float)(res - 1) * size.z;
            for (int x = tx0; x <= tx1; x++)
            {
                float wx = x / (float)(res - 1) * size.x;
                var p = new Vector2(wx, wz);

                // --- distancia y arco sobre el camino ---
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

                // --- peso del camino ---
                float wTrail = bestDist < OuterRadius
                    ? 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(CoreRadius, OuterRadius, bestDist))
                    : 0f;

                // --- peso de la meseta ---
                float dMesa = Vector2.Distance(p, mesaM);
                float wMesa = dMesa < MesaApron
                    ? 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(MesaRadius, MesaApron, dMesa))
                    : 0f;

                float w = Mathf.Max(wTrail, wMesa);
                if (w <= 0.002f) continue;

                float target;
                if (wMesa >= wTrail) target = mesaElev;
                else
                {
                    float f = bestAlong / totalLen * (n - 1);
                    int i0 = Mathf.Clamp(Mathf.FloorToInt(f), 0, n - 2);
                    float ft = f - i0;
                    target = Mathf.Lerp(smooth[i0], smooth[i0 + 1], ft);
                }

                float before = (float)(BaseElev + heights[z, x] * relief);
                float after = Mathf.Lerp(before, target, w);
                // la meseta aplana; el camino solo ajusta: nunca mueve mas de 30 m en un texel
                after = Mathf.Clamp(after, before - 30f, before + 30f);
                heights[z, x] = (float)((after - BaseElev) / relief);

                float delta = after - before;
                if (Mathf.Abs(delta) > 0.05f) touched++;
                if (delta < 0f) maxCut = Mathf.Max(maxCut, -delta); else maxFill = Mathf.Max(maxFill, delta);
            }
        }

        data.SetHeights(0, 0, heights);
        EditorUtility.SetDirty(data);
        log.AppendLine($"tallado: muestras tocadas={touched}, corte max={maxCut:F1} m, relleno max={maxFill:F1} m");

        // ---------------------------------------------- 6. splat: roca en camino, meseta y pendientes
        var layers = data.terrainLayers;
        if (layers != null && layers.Length >= 2)
        {
            int ares = data.alphamapResolution;
            var maps = new float[ares, ares, 2];
            float rockPct = 0f;
            for (int ay = 0; ay < ares; ay++)
                for (int ax = 0; ax < ares; ax++)
                {
                    float slope = data.GetSteepness(ax / (float)(ares - 1), ay / (float)(ares - 1));
                    float rockW = Mathf.SmoothStep(0f, 1f, (slope - 22f) / 18f);

                    var p = new Vector2(ax / (float)(ares - 1) * size.x, ay / (float)(ares - 1) * size.z);
                    float dTrail = float.MaxValue;
                    for (int i = 1; i < pts.Length; i++)
                    {
                        Vector2 a = pts[i - 1], b = pts[i];
                        Vector2 ab = b - a;
                        float len2 = ab.sqrMagnitude;
                        float t = len2 < 1e-4f ? 0f : Mathf.Clamp01(Vector2.Dot(p - a, ab) / len2);
                        dTrail = Mathf.Min(dTrail, Vector2.Distance(p, a + ab * t));
                    }
                    if (dTrail < CoreRadius) rockW = Mathf.Max(rockW, 0.85f);
                    if (Vector2.Distance(p, mesaM) < MesaRadius) rockW = Mathf.Max(rockW, 0.9f);

                    if (rockW > 0.5f) rockPct++;
                    maps[ay, ax, 0] = 1f - rockW;
                    maps[ay, ax, 1] = rockW;
                }
            data.SetAlphamaps(0, 0, maps);
            log.AppendLine($"splat {ares}x{ares}: roca {rockPct * 100f / (ares * ares):F1}%");
        }
        else log.AppendLine("aviso: faltan capas de terreno");

        // ---------------------------------------------- 7. rehornear y guardar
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

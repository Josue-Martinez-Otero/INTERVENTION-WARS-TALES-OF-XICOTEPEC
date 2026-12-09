using System.Collections.Generic;
using System.IO;
using System.Text;
using Unity.AI.Navigation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace InterventionWars.EditorTools
{
    /// <summary>
    /// Abre la trocha jugable de cada nivel: traza el camino más suave posible entre los
    /// puntos de la misión, talla un corredor con pendiente limitada, despeja los árboles,
    /// pinta tierra y rehornea el NavMesh.
    ///
    /// La traza se busca con A* sobre el propio heightmap (coste = distancia × penalización
    /// por pendiente), no derivándola de NavMesh.CalculatePath — ese NavMesh está partido en
    /// islas y dejaba huecos de 130-270 m. Como el corredor se talla después con pendiente
    /// máxima controlada, es caminable por construcción y el horneado une las islas previas.
    /// </summary>
    public static class BuildLevelTrails
    {
        private const string Level1 = "Assets/Scenes/Level1_FogForest.unity";
        private const string Level2 = "Assets/Scenes/Level2_HydroDam.unity";
        private const string Level3 = "Assets/Scenes/Level3_CrestBastion.unity";

        // --- geometría de la trocha (metros) ---
        private const float CoreRadius = 4.5f;    // cinta caminable
        private const float OuterRadius = 16f;    // hasta aquí llega el rebaje del terreno
        private const float ClearRadius = 8.5f;   // radio libre de árboles
        private const float PaintCore = 4.0f;     // tierra a plena opacidad
        private const float PaintEdge = 11.0f;    // borde difuso de la tierra
        private const float MaxCutFill = 10f;     // corte/relleno máximo por texel
        private const float MaxGrade = 16f;       // pendiente máxima de la rasante (grados)
        private const float SampleStep = 3f;      // paso de muestreo de la ruta

        // --- buscador de traza ---
        private const float SearchCell = 3f;      // lado de celda de la rejilla de búsqueda
        private const float SoftGrade = 12f;      // a partir de aquí la traza paga sobrecoste
        private const float BlockGrade = 34f;     // escarpe: penalización fuerte
        private const float DeathGrade = 46f;     // pared: casi bloqueada
        private const float CorridorFree = 110f;  // desvío gratis respecto de la recta del tramo
        private const float EdgeMargin = 8f;      // margen al borde del terreno
        private const int MaxExpansions = 4000000;

        private static readonly int[] DX = { 1, -1, 0, 0, 1, 1, -1, -1 };
        private static readonly int[] DZ = { 0, 0, 1, -1, 1, -1, 1, -1 };

        // --- rutas: marcadores y puntos de paso (x,z en metros de mundo) ---
        private static readonly object[][] Route1 =
        {
            new object[] { "TP_BaseAliada", "TP_ZonaEmboscada" },
            new object[] { "TP_ZonaEmboscada", "TP_Inhibidor_01" },
            new object[] { "TP_ZonaEmboscada", "TP_Inhibidor_03" },
            new object[] { "TP_BaseAliada", "TP_Inhibidor_02" }
        };

        private static readonly object[][] Route2 =
        {
            new object[] { "TP_BaseAliada", "TP_TrochaBajada", "TP_FinTrocha" }
        };

        private static readonly object[][] Route3 =
        {
            new object[]
            {
                "TP_BaseAliada", "TP_TrochaTerraza", "TP_TrochaGiro",
                "TP_TrochaFranja", "TP_FaldaBastion", "TP_MesetaBastion", "TP_CimaCeiba"
            }
        };

        // --- zonas prohibidas (minX, minZ, maxX, maxZ) en metros de mundo ---
        // N1: cauce de Agua_Barranco_Neblinas (x 354..634, z 168..350).
        private static readonly object[][] Blocked1 =
        {
            new object[] { 350f, 164f, 640f, 356f }
        };
        private static readonly object[][] Blocked2 = new object[0][];
        private static readonly object[][] Blocked3 = new object[0][];

        public static void Build1() => Build(Level1, Route1, Blocked1, "N1");
        public static void Build2() => Build(Level2, Route2, Blocked2, "N2");
        public static void Build3() => Build(Level3, Route3, Blocked3, "N3");

        private static void Build(string scenePath, object[][] routeSpec, object[][] blockedSpec, string tag)
        {
            var sb = new StringBuilder();
            var scene = EditorSceneManager.OpenScene(scenePath);
            sb.AppendLine($"[TRAIL] === {tag} {scenePath} ===");

            var terrain = Terrain.activeTerrain;
            if (!terrain) { Debug.Log("[TRAIL] sin Terrain"); return; }

            var data = terrain.terrainData;
            Vector3 origin = terrain.transform.position;
            Vector3 size = data.size;
            int res = data.heightmapResolution;

            var heights = data.GetHeights(0, 0, res, res);

            // ------------------------------------------------ 1. traza buscada con A*
            var grid = new PathGrid(terrain, heights, res, blockedSpec);
            var routes = ResolveRoutes(routeSpec, grid, sb);
            if (routes.Count == 0) { Debug.Log(sb.ToString()); return; }

            // ------------------------------------------------ 2. campo de distancias
            var dist = new float[res, res];
            var along = new float[res, res];
            var owner = new int[res, res];
            for (int z = 0; z < res; z++)
                for (int x = 0; x < res; x++) { dist[z, x] = float.MaxValue; owner[z, x] = -1; }

            for (int c = 0; c < routes.Count; c++)
            {
                var pts = routes[c];
                float cumulative = 0f;
                for (int i = 1; i < pts.Count; i++)
                {
                    Vector2 a = pts[i - 1], b = pts[i];
                    float segLength = Vector2.Distance(a, b);
                    if (segLength <= 0.001f) continue;

                    int x0 = Mathf.Clamp(Mathf.FloorToInt((Mathf.Min(a.x, b.x) - OuterRadius - origin.x) / size.x * (res - 1)), 0, res - 1);
                    int x1 = Mathf.Clamp(Mathf.CeilToInt((Mathf.Max(a.x, b.x) + OuterRadius - origin.x) / size.x * (res - 1)), 0, res - 1);
                    int z0 = Mathf.Clamp(Mathf.FloorToInt((Mathf.Min(a.y, b.y) - OuterRadius - origin.z) / size.z * (res - 1)), 0, res - 1);
                    int z1 = Mathf.Clamp(Mathf.CeilToInt((Mathf.Max(a.y, b.y) + OuterRadius - origin.z) / size.z * (res - 1)), 0, res - 1);

                    for (int z = z0; z <= z1; z++)
                    {
                        float wz = origin.z + z / (float)(res - 1) * size.z;
                        for (int x = x0; x <= x1; x++)
                        {
                            float wx = origin.x + x / (float)(res - 1) * size.x;
                            var p = new Vector2(wx, wz);
                            float d = DistanceToSegment(p, a, b);
                            if (d >= dist[z, x]) continue;

                            Vector2 ab = b - a;
                            float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / (segLength * segLength));
                            dist[z, x] = d;
                            along[z, x] = cumulative + segLength * t;
                            owner[z, x] = c;
                        }
                    }
                    cumulative += segLength;
                }
            }

            // ------------------------------------------------ 3. rasante suavizada y con pendiente tope
            var profiles = new float[routes.Count][];
            for (int c = 0; c < routes.Count; c++)
            {
                var pts = routes[c];
                var raw = new float[pts.Count];
                for (int i = 0; i < pts.Count; i++)
                    raw[i] = terrain.SampleHeight(new Vector3(pts[i].x, 0f, pts[i].y)) + terrain.transform.position.y;

                // a) suavizado de la lectura del terreno
                var smooth = new float[pts.Count];
                const int window = 4;
                for (int i = 0; i < pts.Count; i++)
                {
                    float sum = 0f;
                    int count = 0;
                    for (int k = -window; k <= window; k++)
                    {
                        int idx = Mathf.Clamp(i + k, 0, pts.Count - 1);
                        sum += raw[idx];
                        count++;
                    }
                    smooth[i] = sum / count;
                }

                // b) la rasante nunca se cuelga del suelo más de MaxCutFill, y dentro de esa banda
                //    se suaviza la pendiente todo lo posible. La banda es la restricción dura: es
                //    lo que evita que el corredor se convierta en un puente de 150 m sobre un barranco.
                for (int i = 0; i < smooth.Length; i++)
                    smooth[i] = Mathf.Clamp(smooth[i], raw[i] - MaxCutFill, raw[i] + MaxCutFill);

                float maxDelta = Mathf.Tan(MaxGrade * Mathf.Deg2Rad) * SampleStep;
                for (int pass = 0; pass < 16; pass++)
                {
                    for (int i = 1; i < smooth.Length; i++)
                        smooth[i] = Mathf.Clamp(smooth[i], smooth[i - 1] - maxDelta, smooth[i - 1] + maxDelta);
                    for (int i = smooth.Length - 2; i >= 0; i--)
                        smooth[i] = Mathf.Clamp(smooth[i], smooth[i + 1] - maxDelta, smooth[i + 1] + maxDelta);
                    for (int i = 0; i < smooth.Length; i++)
                        smooth[i] = Mathf.Clamp(smooth[i], raw[i] - MaxCutFill, raw[i] + MaxCutFill);
                }

                profiles[c] = smooth;

                float length = 0f, worst = 0f;
                for (int i = 1; i < pts.Count; i++)
                {
                    length += Vector2.Distance(pts[i - 1], pts[i]);
                    float grade = Mathf.Abs(smooth[i] - smooth[i - 1]) / SampleStep;
                    worst = Mathf.Max(worst, grade);
                }

                sb.AppendLine($"[TRAIL] ruta {c}: {Vector2.Distance(pts[0], pts[pts.Count - 1]):F0} m recta / {length:F0} m de traza, " +
                              $"cota {raw[0]:F0} -> {raw[raw.Length - 1]:F0} m, rasante {smooth[0]:F0} -> {smooth[smooth.Length - 1]:F0} m, " +
                              $"pendiente max {Mathf.Atan(worst) * Mathf.Rad2Deg:F1}°");
            }

            // ------------------------------------------------ 4. tallar la banda
            int touched = 0;
            float maxCut = 0f, maxFill = 0f, capped = 0f;
            for (int z = 0; z < res; z++)
            {
                for (int x = 0; x < res; x++)
                {
                    float d = dist[z, x];
                    if (d > OuterRadius || owner[z, x] < 0) continue;

                    float w = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(CoreRadius, OuterRadius, d));
                    if (w <= 0.002f) continue;

                    var profile = profiles[owner[z, x]];
                    int idx = Mathf.Clamp(Mathf.RoundToInt(along[z, x] / SampleStep), 0, profile.Length - 1);
                    float targetNorm = (profile[idx] - origin.y) / size.y;

                    float delta = (targetNorm - heights[z, x]) * size.y;
                    float limited = Mathf.Clamp(delta, -MaxCutFill, MaxCutFill);
                    if (Mathf.Abs(delta - limited) > 0.05f) capped = Mathf.Max(capped, Mathf.Abs(delta));

                    heights[z, x] += limited / size.y * w * 0.95f;
                    if (Mathf.Abs(limited) > 0.05f) touched++;
                    if (limited < 0f) maxCut = Mathf.Max(maxCut, -limited); else maxFill = Mathf.Max(maxFill, limited);
                }
            }
            data.SetHeights(0, 0, heights);

            // ------------------------------------------------ 5. despejar árboles
            var trees = data.treeInstances;
            var kept = new List<TreeInstance>(trees.Length);
            int removed = 0;
            for (int i = 0; i < trees.Length; i++)
            {
                var tree = trees[i];
                if (SampleField(dist, res, tree.position.x, tree.position.z) < ClearRadius) { removed++; continue; }
                kept.Add(tree);
            }
            data.SetTreeInstances(kept.ToArray(), true);

            // ------------------------------------------------ 6. pintar tierra
            string paintLog = PaintTrail(data, dist, res);

            // ------------------------------------------------ 7. rehornear y guardar
            EditorUtility.SetDirty(data);
            sb.AppendLine($"[TRAIL] terreno tocado={touched} corte max={maxCut:F1} m relleno max={maxFill:F1} m " +
                          $"recortado={capped:F1} m");
            sb.AppendLine($"[TRAIL] árboles: {trees.Length} -> {kept.Count} (quitados {removed})");
            sb.AppendLine(paintLog);

            foreach (var surface in Object.FindObjectsByType<NavMeshSurface>(FindObjectsSortMode.None))
            {
                surface.BuildNavMesh();
                sb.AppendLine($"[TRAIL] NavMesh rehorneado por [{surface.name}]");
            }

            var active = EditorSceneManager.GetActiveScene();
            EditorSceneManager.MarkSceneDirty(active);
            EditorSceneManager.SaveScene(active);
            sb.AppendLine("[TRAIL] escena guardada");
            Debug.Log(sb.ToString());
        }

        private static void ClampGrade(float[] profile, float gradeDeg)
        {
            float maxDelta = Mathf.Tan(gradeDeg * Mathf.Deg2Rad) * SampleStep;
            for (int i = 1; i < profile.Length; i++)
                profile[i] = Mathf.Clamp(profile[i], profile[i - 1] - maxDelta, profile[i - 1] + maxDelta);
            for (int i = profile.Length - 2; i >= 0; i--)
                profile[i] = Mathf.Clamp(profile[i], profile[i + 1] - maxDelta, profile[i + 1] + maxDelta);
        }

        // ============================================================ TRAZA: A* DE MÍNIMA PENDIENTE
        private sealed class PathGrid
        {
            private readonly int _nx, _nz;
            private readonly float[] _h;
            private readonly Vector3 _origin;
            private readonly Vector3 _size;
            private readonly List<Rect> _blocked = new List<Rect>();
            private Vector2 _from, _to;

            public PathGrid(Terrain terrain, float[,] heights, int res, object[][] blockedSpec)
            {
                _origin = terrain.transform.position;
                _size = terrain.terrainData.size;
                _nx = Mathf.CeilToInt(_size.x / SearchCell) + 1;
                _nz = Mathf.CeilToInt(_size.z / SearchCell) + 1;
                _h = new float[_nx * _nz];

                for (int cz = 0; cz < _nz; cz++)
                {
                    float v = cz * SearchCell / _size.z;
                    for (int cx = 0; cx < _nx; cx++)
                    {
                        float u = cx * SearchCell / _size.x;
                        _h[cz * _nx + cx] = _origin.y + SampleNorm(heights, res, u, v) * _size.y;
                    }
                }

                if (blockedSpec != null)
                    foreach (var b in blockedSpec)
                    {
                        var r = (object[])b;
                        _blocked.Add(new Rect((float)r[0], (float)r[1],
                            (float)r[2] - (float)r[0], (float)r[3] - (float)r[1]));
                    }
            }

            private Vector2 World(int cx, int cz) =>
                new Vector2(_origin.x + cx * SearchCell, _origin.z + cz * SearchCell);

            private bool Blocked(int cx, int cz)
            {
                Vector2 w = World(cx, cz);
                if (w.x < _origin.x + EdgeMargin || w.x > _origin.x + _size.x - EdgeMargin) return true;
                if (w.y < _origin.z + EdgeMargin || w.y > _origin.z + _size.z - EdgeMargin) return true;
                for (int i = 0; i < _blocked.Count; i++)
                    if (_blocked[i].Contains(w)) return true;
                return false;
            }

            private void ToCell(Vector2 w, out int cx, out int cz)
            {
                cx = Mathf.Clamp(Mathf.RoundToInt((w.x - _origin.x) / SearchCell), 0, _nx - 1);
                cz = Mathf.Clamp(Mathf.RoundToInt((w.y - _origin.z) / SearchCell), 0, _nz - 1);
            }

            private bool SnapWalkable(ref int cx, ref int cz)
            {
                if (!Blocked(cx, cz)) return true;
                for (int r = 1; r <= 30; r++)
                    for (int dz = -r; dz <= r; dz++)
                        for (int dx = -r; dx <= r; dx++)
                        {
                            if (Mathf.Abs(dx) != r && Mathf.Abs(dz) != r) continue;
                            int nx = cx + dx, nz = cz + dz;
                            if (nx < 0 || nz < 0 || nx >= _nx || nz >= _nz) continue;
                            if (Blocked(nx, nz)) continue;
                            cx = nx; cz = nz; return true;
                        }
                return false;
            }

            public List<Vector2> Find(Vector2 start, Vector2 goal, out string note)
            {
                note = "";
                _from = start; _to = goal;
                ToCell(start, out int sx, out int sz);
                ToCell(goal, out int gx, out int gz);
                if (!SnapWalkable(ref sx, ref sz)) { note = "inicio bloqueado"; return null; }
                if (!SnapWalkable(ref gx, ref gz)) { note = "fin bloqueado"; return null; }

                int n = _nx * _nz;
                var g = new float[n];
                for (int i = 0; i < n; i++) g[i] = float.MaxValue;
                var came = new int[n];
                for (int i = 0; i < n; i++) came[i] = -1;
                var closed = new bool[n];

                var heap = new MinHeap(1024);
                int s = sz * _nx + sx, t = gz * _nx + gx;
                if (s == t) { note = "tramo nulo"; return null; }

                g[s] = 0f;
                heap.Push(s, Heuristic(sx, sz, gx, gz));

                int expansions = 0;
                bool reached = false;
                while (heap.Count > 0)
                {
                    int cur = heap.Pop();
                    if (closed[cur]) continue;
                    closed[cur] = true;
                    if (cur == t) { reached = true; break; }
                    if (++expansions > MaxExpansions) { note = "demasiadas expansiones"; return null; }

                    int cx = cur % _nx, cz = cur / _nx;
                    for (int d = 0; d < 8; d++)
                    {
                        int nx = cx + DX[d], nz = cz + DZ[d];
                        if (nx < 0 || nz < 0 || nx >= _nx || nz >= _nz) continue;
                        int ni = nz * _nx + nx;
                        if (closed[ni] || Blocked(nx, nz)) continue;

                        bool diag = DX[d] != 0 && DZ[d] != 0;
                        float dist = diag ? SearchCell * 1.41421356f : SearchCell;
                        float slope = Mathf.Atan2(Mathf.Abs(_h[ni] - _h[cur]), dist) * Mathf.Rad2Deg;

                        float mult = 1f + 9f * Mathf.Pow(slope / SoftGrade, 3f);
                        if (slope > BlockGrade) mult += 400f;
                        if (slope > DeathGrade) mult += 8000f;

                        // corredor: no alejarse de la recta del tramo más de lo necesario
                        float off = DistanceToSegment(new Vector2(_origin.x + nx * SearchCell, _origin.z + nz * SearchCell), _from, _to);
                        if (off > CorridorFree) mult *= 1f + (off - CorridorFree) * 0.015f;

                        float ng = g[cur] + dist * mult;
                        if (ng >= g[ni]) continue;
                        g[ni] = ng;
                        came[ni] = cur;
                        heap.Push(ni, ng + Heuristic(nx, nz, gx, gz));
                    }
                }

                if (!reached) { note = "sin ruta"; return null; }

                var cells = new List<int>();
                for (int c = t; c >= 0; c = came[c]) { cells.Add(c); if (c == s) break; }
                cells.Reverse();

                var pts = new List<Vector2>(cells.Count);
                foreach (int c in cells) pts.Add(World(c % _nx, c / _nx));
                return pts;
            }

            private static float Heuristic(int cx, int cz, int gx, int gz)
            {
                float dx = Mathf.Abs(cx - gx), dz = Mathf.Abs(cz - gz);
                float min = Mathf.Min(dx, dz), max = Mathf.Max(dx, dz);
                return (max - min + min * 1.41421356f) * SearchCell;
            }
        }

        private sealed class MinHeap
        {
            private float[] _key;
            private int[] _val;
            private int _count;

            public MinHeap(int capacity) { _key = new float[capacity]; _val = new int[capacity]; }
            public int Count => _count;

            public void Push(int value, float key)
            {
                if (_count == _key.Length)
                {
                    System.Array.Resize(ref _key, _count * 2);
                    System.Array.Resize(ref _val, _count * 2);
                }
                int c = _count++;
                _key[c] = key; _val[c] = value;
                while (c > 0)
                {
                    int p = (c - 1) >> 1;
                    if (_key[p] <= _key[c]) break;
                    Swap(p, c); c = p;
                }
            }

            public int Pop()
            {
                int top = _val[0];
                _count--;
                if (_count > 0)
                {
                    _key[0] = _key[_count]; _val[0] = _val[_count];
                    int p = 0;
                    while (true)
                    {
                        int l = 2 * p + 1, r = l + 1, m = p;
                        if (l < _count && _key[l] < _key[m]) m = l;
                        if (r < _count && _key[r] < _key[m]) m = r;
                        if (m == p) break;
                        Swap(p, m); p = m;
                    }
                }
                return top;
            }

            private void Swap(int a, int b)
            {
                float tk = _key[a]; _key[a] = _key[b]; _key[b] = tk;
                int tv = _val[a]; _val[a] = _val[b]; _val[b] = tv;
            }
        }

        // ============================================================ ARMADO DE LA POLILÍNEA
        private static List<List<Vector2>> ResolveRoutes(object[][] spec, PathGrid grid, StringBuilder log)
        {
            var routes = new List<List<Vector2>>();
            for (int r = 0; r < spec.Length; r++)
            {
                var anchors = new List<Vector2>();
                bool ok = true;
                foreach (var entry in spec[r])
                {
                    if (entry is string markerName)
                    {
                        var go = GameObject.Find(markerName);
                        if (!go) { log.AppendLine($"[TRAIL]   falta el marcador {markerName}"); ok = false; break; }
                        anchors.Add(new Vector2(go.transform.position.x, go.transform.position.z));
                    }
                    else if (entry is Vector2 via) anchors.Add(via);
                }

                if (!ok || anchors.Count < 2) continue;

                var path = new List<Vector2>();
                for (int i = 1; i < anchors.Count; i++)
                {
                    var seg = grid.Find(anchors[i - 1], anchors[i], out string note);
                    if (seg == null)
                    {
                        log.AppendLine($"[TRAIL]   ruta {r} tramo {i - 1}->{i}: A* sin resultado ({note}); se usa recta");
                        seg = new List<Vector2> { anchors[i - 1], anchors[i] };
                    }
                    path.AddRange(seg);
                }

                // quitar duplicados consecutivos
                var dedup = new List<Vector2> { path[0] };
                for (int i = 1; i < path.Count; i++)
                    if (Vector2.Distance(path[i], dedup[dedup.Count - 1]) > 0.5f) dedup.Add(path[i]);

                var smoothed = SmoothPolyline(dedup, 3);

                var polyline = new List<Vector2> { smoothed[0] };
                for (int i = 1; i < smoothed.Count; i++)
                {
                    Vector2 a = smoothed[i - 1], b = smoothed[i];
                    float length = Vector2.Distance(a, b);
                    int steps = Mathf.Max(1, Mathf.CeilToInt(length / SampleStep));
                    for (int s = 1; s <= steps; s++) polyline.Add(Vector2.Lerp(a, b, s / (float)steps));
                }
                routes.Add(polyline);
            }
            return routes;
        }

        private static List<Vector2> SmoothPolyline(List<Vector2> pts, int window)
        {
            if (pts.Count < 3) return pts;
            var outp = new List<Vector2>(pts.Count);
            for (int i = 0; i < pts.Count; i++)
            {
                if (i == 0 || i == pts.Count - 1) { outp.Add(pts[i]); continue; }
                Vector2 sum = Vector2.zero;
                int count = 0;
                for (int k = -window; k <= window; k++)
                {
                    int j = Mathf.Clamp(i + k, 0, pts.Count - 1);
                    sum += pts[j];
                    count++;
                }
                outp.Add(sum / count);
            }
            return outp;
        }

        private static float SampleNorm(float[,] h, int res, float u, float v)
        {
            float fx = Mathf.Clamp01(u) * (res - 1);
            float fz = Mathf.Clamp01(v) * (res - 1);
            int x0 = Mathf.Clamp(Mathf.FloorToInt(fx), 0, res - 2);
            int z0 = Mathf.Clamp(Mathf.FloorToInt(fz), 0, res - 2);
            float tx = fx - x0, tz = fz - z0;
            float a = Mathf.Lerp(h[z0, x0], h[z0, x0 + 1], tx);
            float b = Mathf.Lerp(h[z0 + 1, x0], h[z0 + 1, x0 + 1], tx);
            return Mathf.Lerp(a, b, tz);
        }

        private static float SampleField(float[,] field, int res, float u, float v)
        {
            int x = Mathf.Clamp(Mathf.RoundToInt(u * (res - 1)), 0, res - 1);
            int z = Mathf.Clamp(Mathf.RoundToInt(v * (res - 1)), 0, res - 1);
            return field[z, x];
        }

        private static float DistanceToSegment(Vector2 p, Vector2 a, Vector2 b)
        {
            Vector2 ab = b - a;
            float length2 = ab.sqrMagnitude;
            if (length2 < 1e-4f) return Vector2.Distance(p, a);
            float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / length2);
            return Vector2.Distance(p, a + ab * t);
        }

        // ============================================================ TERRENO: TIERRA
        private static string PaintTrail(TerrainData data, float[,] dist, int res)
        {
            var log = new StringBuilder();
            var texture = EnsureTrailTexture();
            if (!texture) return "[TRAIL] no se pudo crear la textura de tierra";
            var layer = EnsureTrailLayer(texture);
            if (!layer) return "[TRAIL] no se pudo crear la capa de tierra";

            var layers = new List<TerrainLayer>(data.terrainLayers);
            int trailIndex = layers.FindIndex(l => l == layer);
            if (trailIndex < 0)
            {
                layers.Add(layer);
                data.terrainLayers = layers.ToArray();
                trailIndex = layers.Count - 1;
                log.AppendLine($"[TRAIL] capa de tierra añadida como índice {trailIndex}");
            }

            int alphaRes = data.alphamapResolution;
            var maps = new float[alphaRes, alphaRes, layers.Count];
            if (trailIndex > 0)
            {
                var existing = data.GetAlphamaps(0, 0, alphaRes, alphaRes);
                int oldLayers = existing.GetLength(2);
                for (int y = 0; y < alphaRes; y++)
                    for (int x = 0; x < alphaRes; x++)
                        for (int l = 0; l < oldLayers && l < trailIndex; l++)
                            maps[y, x, l] = existing[y, x, l];
            }

            int painted = 0;
            for (int y = 0; y < alphaRes; y++)
            {
                float v = y / (float)(alphaRes - 1);
                for (int x = 0; x < alphaRes; x++)
                {
                    float u = x / (float)(alphaRes - 1);
                    float weight = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(PaintCore, PaintEdge, SampleField(dist, res, u, v)));
                    if (weight <= 0.01f) continue;

                    for (int l = 0; l < layers.Count - 1; l++) maps[y, x, l] *= 1f - weight;
                    maps[y, x, trailIndex] = weight;
                    painted++;
                }
            }

            for (int y = 0; y < alphaRes; y++)
                for (int x = 0; x < alphaRes; x++)
                {
                    float sum = 0f;
                    for (int l = 0; l < layers.Count; l++) sum += maps[y, x, l];
                    if (sum <= 0f) { maps[y, x, 0] = 1f; continue; }
                    if (Mathf.Abs(sum - 1f) < 0.001f) continue;
                    for (int l = 0; l < layers.Count; l++) maps[y, x, l] /= sum;
                }

            data.SetAlphamaps(0, 0, maps);
            log.AppendLine($"[TRAIL] alphamap {alphaRes}² pintada en {painted} texeles, capas={layers.Count}");
            return log.ToString();
        }

        private static Texture2D EnsureTrailTexture()
        {
            const string path = "Assets/Textures/Terrain/T_TrailDirt.png";
            var existing = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            if (existing) return existing;

            Directory.CreateDirectory(Path.GetDirectoryName(path) ?? "Assets");
            const int size = 256;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, true, false);
            var pixels = new Color[size * size];

            var rng = new System.Random(20261209);
            float ox = (float)rng.NextDouble() * 64f, oy = (float)rng.NextDouble() * 64f;

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float macro = Mathf.PerlinNoise(ox + x * 0.035f, oy + y * 0.035f);
                    float grain = Mathf.PerlinNoise(ox * 2f + x * 0.42f, oy * 2f + y * 0.42f);
                    float pebble = Mathf.PerlinNoise(ox * 3f + x * 0.9f, oy * 3f + y * 0.9f);

                    float v = 0.72f + (macro - 0.5f) * 0.30f + (grain - 0.5f) * 0.16f;
                    if (pebble > 0.78f) v += 0.10f;
                    if (pebble < 0.22f) v -= 0.08f;
                    v = Mathf.Clamp(v, 0.35f, 1.05f);

                    pixels[y * size + x] = new Color(
                        Mathf.Clamp01(0.46f * v),
                        Mathf.Clamp01(0.36f * v),
                        Mathf.Clamp01(0.24f * v), 1f);
                }
            }

            tex.SetPixels(pixels);
            tex.Apply();
            File.WriteAllBytes(path, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);

            if (AssetImporter.GetAtPath(path) is TextureImporter importer)
            {
                importer.wrapMode = TextureWrapMode.Repeat;
                importer.mipmapEnabled = true;
                importer.sRGBTexture = true;
                importer.anisoLevel = 4;
                importer.maxTextureSize = 512;
                importer.filterMode = FilterMode.Trilinear;
                importer.SaveAndReimport();
            }

            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        private static TerrainLayer EnsureTrailLayer(Texture2D texture)
        {
            const string path = "Assets/Materials/Terrain/TL_Trail_Dirt.terrainlayer";
            var layer = AssetDatabase.LoadAssetAtPath<TerrainLayer>(path);
            if (!layer)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path) ?? "Assets");
                layer = new TerrainLayer();
                AssetDatabase.CreateAsset(layer, path);
            }

            layer.diffuseTexture = texture;
            layer.tileSize = new Vector2(6f, 6f);
            layer.metallic = 0f;
            layer.smoothness = 0f;
            layer.normalScale = 1f;
            EditorUtility.SetDirty(layer);
            AssetDatabase.SaveAssets();
            return layer;
        }
    }
}

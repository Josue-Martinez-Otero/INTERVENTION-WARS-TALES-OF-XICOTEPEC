using System.Collections.Generic;
using System.Linq;
using System.Text;
using InterventionWars.Units;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;

namespace InterventionWars.EditorTools
{
    /// <summary>
    /// Coloca guarniciones Ascendidas SOBRE la trocha ya tallada, entre el punto A y el punto B de
    /// cada ruta. La trocha se localiza por la capa de tierra pintada en el alphamap (índice de
    /// TL_Trail_Dirt), se traza con un BFS de 8 vecinos sobre esa máscara y se reparten los puestos
    /// por longitud de arco. Idempotente: borra y rehace el grupo 'Trail_Ambushes'.
    /// </summary>
    public static class AuraTrailGarrison
    {
        private const string DirtLayerName = "TL_Trail_Dirt";
        private const float DirtThreshold = 0.30f;
        private const string AmbushRootName = "Trail_Ambushes";
        private const string WaypointRootName = "TrailRoutes";

        private static readonly string[] Level1Scene = { "Assets/Scenes/Level1_FogForest.unity" };
        private static readonly string[] Level2Scene = { "Assets/Scenes/Level2_HydroDam.unity" };
        private static readonly string[] Level3Scene = { "Assets/Scenes/Level3_CrestBastion.unity" };

        private sealed class Route
        {
            public string Label;
            public string From;
            public string To;
            public float[] Fractions;
            public int SkeletonPerPost;
            public int GuardianPerPost;
            public float PatrolHalfSpan;
        }

        private static readonly Route[] Level1Routes =
        {
            new Route { Label = "Base_Emboscada", From = "TP_BaseAliada", To = "TP_ZonaEmboscada", Fractions = new[] { 0.34f, 0.62f, 0.84f }, SkeletonPerPost = 2, GuardianPerPost = 1, PatrolHalfSpan = 55f },
            new Route { Label = "Emboscada_Inhibidor01", From = "TP_ZonaEmboscada", To = "TP_Inhibidor_01", Fractions = new[] { 0.42f, 0.72f }, SkeletonPerPost = 2, GuardianPerPost = 1, PatrolHalfSpan = 50f },
            new Route { Label = "Emboscada_Inhibidor03", From = "TP_ZonaEmboscada", To = "TP_Inhibidor_03", Fractions = new[] { 0.38f, 0.68f }, SkeletonPerPost = 2, GuardianPerPost = 0, PatrolHalfSpan = 50f },
        };

        private static readonly Route[] Level2Routes =
        {
            new Route { Label = "Base_FinTrocha", From = "TP_BaseAliada", To = "TP_FinTrocha", Fractions = new[] { 0.33f, 0.6f, 0.85f }, SkeletonPerPost = 2, GuardianPerPost = 1, PatrolHalfSpan = 60f },
        };

        private static readonly Route[] Level3Routes =
        {
            new Route { Label = "Base_Meseta", From = "TP_BaseAliada", To = "TP_MesetaBastion", Fractions = new[] { 0.3f, 0.55f, 0.8f }, SkeletonPerPost = 2, GuardianPerPost = 1, PatrolHalfSpan = 60f },
            new Route { Label = "Meseta_Cima", From = "TP_MesetaBastion", To = "TP_CimaCeiba", Fractions = new[] { 0.45f, 0.78f }, SkeletonPerPost = 2, GuardianPerPost = 1, PatrolHalfSpan = 45f },
        };

        public static void Execute() => ExecuteLevel("1");

        public static void Execute2() => ExecuteLevel("2");

        public static void Execute3() => ExecuteLevel("3");

        public static void ExecuteLevel(string level)
        {
            string scenePath;
            Route[] routes;
            switch (level)
            {
                case "2": scenePath = Level2Scene[0]; routes = Level2Routes; break;
                case "3": scenePath = Level3Scene[0]; routes = Level3Routes; break;
                default: scenePath = Level1Scene[0]; routes = Level1Routes; break;
            }

            var scene = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
            if (!scene.IsValid()) { Debug.LogError($"[Garrison] no puedo abrir {scenePath}"); return; }

            Terrain terrain = Terrain.activeTerrain;
            if (!terrain || !terrain.terrainData) { Debug.LogError("[Garrison] sin Terrain"); return; }

            TerrainData data = terrain.terrainData;
            int dirt = FindDirtLayer(data);
            if (dirt < 0) { Debug.LogError("[Garrison] no encuentro la capa de tierra en el alphamap"); return; }

            bool[,] mask = BuildMask(data, dirt);
            var sb = new StringBuilder();
            sb.AppendLine($"[Garrison] escena={scene.name} capa tierra={dirt}");

            Transform squadRoot = FindOrCreate("TacticalLayer/Squads/Enemies_Ascendidos", "Enemies_Ascendidos");
            Transform ambushRoot = squadRoot.Find(AmbushRootName);
            if (ambushRoot)
            {
                int old = ambushRoot.childCount;
                Object.DestroyImmediate(ambushRoot.gameObject);
                sb.AppendLine($"[Garrison] grupo anterior '{AmbushRootName}' eliminado ({old} hijos)");
            }
            ambushRoot = new GameObject(AmbushRootName).transform;
            ambushRoot.SetParent(squadRoot, false);

            Transform wpRoot = FindOrCreate("TacticalLayer/PatrolRoutes", "PatrolRoutes");
            int posts = 0, spawned = 0;

            foreach (Route route in routes)
            {
                Transform a = FindMarker(route.From);
                Transform b = FindMarker(route.To);
                if (!a || !b) { sb.AppendLine($"    ruta {route.Label}: falta {(a ? route.To : route.From)} — omitida"); continue; }

                List<Vector3> path = TraceTrail(terrain, mask, a.position, b.position, out string traceNote);
                if (path == null || path.Count < 8) { sb.AppendLine($"    ruta {route.Label}: traza invalida ({traceNote})"); continue; }

                float length = PathLength(path);
                sb.AppendLine($"    ruta {route.Label}: {path.Count} muestras, {length:F1} m de arco ({traceNote})");

                for (int i = 0; i < route.Fractions.Length; i++)
                {
                    float f = route.Fractions[i];
                    Vector3 spot = PointAtFraction(path, length, f);
                    Vector3 ahead = PointAtFraction(path, length, Mathf.Min(1f, f + 0.03f));
                    Vector3 dir = ahead - spot;
                    dir.y = 0f;
                    if (dir.sqrMagnitude < 0.01f) dir = Vector3.forward;
                    Quaternion facing = Quaternion.LookRotation(dir.normalized, Vector3.up);

                    Transform post = new GameObject($"Ambush_{route.Label}_{i + 1:00}").transform;
                    post.SetParent(ambushRoot, false);
                    post.position = spot;
                    post.rotation = facing;
                    posts++;

                    // Waypoints del puesto: un tramo corto de la propia trocha alrededor del punto.
                    var wps = new List<Transform>();
                    string wpName = $"WPS_{route.Label}_{i + 1:00}";
                    var wpGroup = new GameObject(wpName).transform;
                    wpGroup.SetParent(wpRoot, false);
                    float d0 = length * f;
                    float span = route.PatrolHalfSpan;
                    int k = 0;
                    for (float d = d0 - span; d <= d0 + span + 0.01f; d += span)
                    {
                        Vector3 wpPos = PointAtDistance(path, Mathf.Clamp(d, 0f, length));
                        wpPos = SnapToNavMesh(wpPos);
                        var wp = new GameObject($"WP_{k++}").transform;
                        wp.SetParent(wpGroup, false);
                        wp.position = wpPos;
                        wps.Add(wp);
                    }

                    for (int s = 0; s < route.SkeletonPerPost; s++)
                        spawned += Spawn(spot, facing, s, post, wps, "Enemy_SkeletonSoldier", $"Ambush_{route.Label}_{i + 1:00}_Esqueleto_{s + 1:00}");

                    for (int g = 0; g < route.GuardianPerPost; g++)
                        spawned += Spawn(spot, facing, 10 + g, post, wps, "Enemy_BlazonGuardian", $"Ambush_{route.Label}_{i + 1:00}_Guardian_{g + 1:00}");
                }
            }

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            sb.AppendLine($"[Garrison] {scene.name}: puestos={posts} unidades={spawned} guardado.");
            Debug.Log(sb.ToString());
        }

        private static int FindDirtLayer(TerrainData data)
        {
            for (int i = 0; i < data.terrainLayers.Length; i++)
            {
                var layer = data.terrainLayers[i];
                if (layer && layer.name == DirtLayerName) return i;
            }
            for (int i = 0; i < data.terrainLayers.Length; i++)
            {
                var layer = data.terrainLayers[i];
                if (layer && layer.name.ToLowerInvariant().Contains("trail")) return i;
            }
            return -1;
        }

        private static bool[,] BuildMask(TerrainData data, int dirtLayer)
        {
            int res = data.alphamapResolution;
            float[,,] alpha = data.GetAlphamaps(0, 0, res, res);
            var mask = new bool[res, res];
            for (int y = 0; y < res; y++)
                for (int x = 0; x < res; x++)
                    mask[y, x] = alpha[y, x, dirtLayer] > DirtThreshold;
            return mask;
        }

        private static Vector2Int WorldToCell(Terrain terrain, Vector3 world, int res)
        {
            Vector3 origin = terrain.transform.position;
            Vector3 size = terrain.terrainData.size;
            float nx = (world.x - origin.x) / size.x;
            float nz = (world.z - origin.z) / size.z;
            return new Vector2Int(
                Mathf.Clamp(Mathf.RoundToInt(nx * (res - 1)), 0, res - 1),
                Mathf.Clamp(Mathf.RoundToInt(nz * (res - 1)), 0, res - 1));
        }

        private static Vector3 CellToWorld(Terrain terrain, int x, int y, int res)
        {
            Vector3 origin = terrain.transform.position;
            Vector3 size = terrain.terrainData.size;
            var p = new Vector3(
                origin.x + (x / (float)(res - 1)) * size.x,
                0f,
                origin.z + (y / (float)(res - 1)) * size.z);
            p.y = terrain.SampleHeight(p) + terrain.transform.position.y;
            return p;
        }

        private static Vector2Int NearestMaskCell(bool[,] mask, Vector2Int from, int radius)
        {
            int res = mask.GetLength(0);
            Vector2Int best = new Vector2Int(-1, -1);
            float bestD = float.MaxValue;
            int x0 = Mathf.Max(0, from.x - radius), x1 = Mathf.Min(res - 1, from.x + radius);
            int y0 = Mathf.Max(0, from.y - radius), y1 = Mathf.Min(res - 1, from.y + radius);
            for (int y = y0; y <= y1; y++)
                for (int x = x0; x <= x1; x++)
                {
                    if (!mask[y, x]) continue;
                    float d = (x - from.x) * (x - from.x) + (y - from.y) * (y - from.y);
                    if (d < bestD) { bestD = d; best = new Vector2Int(x, y); }
                }
            return best;
        }

        /// <summary>BFS de 8 vecinos sobre la máscara de tierra; devuelve la polilínea en mundo.</summary>
        private static List<Vector3> TraceTrail(Terrain terrain, bool[,] mask, Vector3 from, Vector3 to, out string note)
        {
            int res = mask.GetLength(0);
            Vector2Int start = NearestMaskCell(mask, WorldToCell(terrain, from, res), 40);
            Vector2Int goal = NearestMaskCell(mask, WorldToCell(terrain, to, res), 40);
            note = string.Empty;
            if (start.x < 0 || goal.x < 0) { note = "extremos fuera de la máscara"; return null; }

            var prev = new int[res * res];
            for (int i = 0; i < prev.Length; i++) prev[i] = -1;
            var queue = new Queue<Vector2Int>();
            int startIdx = start.y * res + start.x;
            int goalIdx = goal.y * res + goal.x;
            prev[startIdx] = startIdx;
            queue.Enqueue(start);

            var offsets = new[]
            {
                new Vector2Int(1, 0), new Vector2Int(-1, 0), new Vector2Int(0, 1), new Vector2Int(0, -1),
                new Vector2Int(1, 1), new Vector2Int(1, -1), new Vector2Int(-1, 1), new Vector2Int(-1, -1),
            };

            bool found = false;
            while (queue.Count > 0)
            {
                Vector2Int c = queue.Dequeue();
                if (c.x == goal.x && c.y == goal.y) { found = true; break; }
                foreach (var o in offsets)
                {
                    int nx = c.x + o.x, ny = c.y + o.y;
                    if (nx < 0 || ny < 0 || nx >= res || ny >= res) continue;
                    if (!mask[ny, nx]) continue;
                    int idx = ny * res + nx;
                    if (prev[idx] != -1) continue;
                    prev[idx] = c.y * res + c.x;
                    queue.Enqueue(new Vector2Int(nx, ny));
                }
            }

            if (!found) { note = "la capa de tierra no conecta A con B"; return null; }

            var cells = new List<Vector2Int>();
            int cur = goalIdx;
            int guard = 0;
            while (cur != startIdx && guard++ < res * res)
            {
                cells.Add(new Vector2Int(cur % res, cur / res));
                cur = prev[cur];
            }
            cells.Add(start);
            cells.Reverse();

            var path = new List<Vector3>(cells.Count);
            int stride = Mathf.Max(1, cells.Count / 400);
            for (int i = 0; i < cells.Count; i += stride)
                path.Add(CellToWorld(terrain, cells[i].x, cells[i].y, res));
            Vector3 lastPt = CellToWorld(terrain, goal.x, goal.y, res);
            if ((path[path.Count - 1] - lastPt).sqrMagnitude > 0.25f) path.Add(lastPt);

            note = $"{cells.Count} celdas";
            return path;
        }

        private static float PathLength(List<Vector3> path)
        {
            float total = 0f;
            for (int i = 1; i < path.Count; i++) total += Vector3.Distance(path[i - 1], path[i]);
            return total;
        }

        private static Vector3 PointAtFraction(List<Vector3> path, float length, float fraction) =>
            PointAtDistance(path, Mathf.Clamp01(fraction) * length);

        private static Vector3 PointAtDistance(List<Vector3> path, float target)
        {
            float walked = 0f;
            for (int i = 1; i < path.Count; i++)
            {
                float seg = Vector3.Distance(path[i - 1], path[i]);
                if (walked + seg >= target)
                {
                    float t = seg > 0.0001f ? (target - walked) / seg : 0f;
                    Vector3 p = Vector3.Lerp(path[i - 1], path[i], t);
                    p.y = path[i - 1].y + (path[i].y - path[i - 1].y) * t;
                    return p;
                }
                walked += seg;
            }
            return path[path.Count - 1];
        }

        private static Vector3 SnapToNavMesh(Vector3 p)
        {
            if (NavMesh.SamplePosition(p, out NavMeshHit hit, 12f, NavMesh.AllAreas))
            {
                Vector3 snapped = hit.position;
                snapped.y = p.y;
                return snapped;
            }
            return p;
        }

        private static int Spawn(Vector3 center, Quaternion facing, int ring, Transform parent, List<Transform> waypoints, string prefabName, string name)
        {
            string prefabPath = $"Assets/Prefabs/Enemies/{prefabName}.prefab";
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
            if (!prefab) { Debug.LogError($"[Garrison] falta el prefab {prefabPath}"); return 0; }

            float angle = ring * 2.399963f; // espiral áurea: reparto estable sin solapes
            float radius = 1.5f + (ring % 10) * 0.85f;
            Vector3 offset = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * radius;
            Vector3 pos = center + offset;
            if (Terrain.activeTerrain) pos.y = Terrain.activeTerrain.SampleHeight(pos) + Terrain.activeTerrain.transform.position.y;
            pos = SnapToNavMesh(pos);

            var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
            go.name = name;
            go.transform.position = pos;
            go.transform.rotation = facing * Quaternion.Euler(0f, angle * Mathf.Rad2Deg * 0.35f, 0f);

            var patrol = go.GetComponent<EnemyPatrol>();
            if (patrol && waypoints != null && waypoints.Count > 0)
                SetWaypoints(patrol, waypoints);
            return 1;
        }

        private static void SetWaypoints(EnemyPatrol patrol, List<Transform> waypoints)
        {
            var so = new SerializedObject(patrol);
            SerializedProperty list = so.FindProperty("waypoints");
            list.ClearArray();
            list.arraySize = waypoints.Count;
            for (int i = 0; i < waypoints.Count; i++)
                list.GetArrayElementAtIndex(i).objectReferenceValue = waypoints[i];
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static Transform FindMarker(string name)
        {
            foreach (var t in Object.FindObjectsByType<Transform>(FindObjectsSortMode.None))
                if (t.name == name) return t;
            return null;
        }

        private static Transform FindOrCreate(string path, string leaf)
        {
            var existing = GameObject.Find(path);
            if (existing) return existing.transform;
            var parentPath = path.Contains("/") ? path.Substring(0, path.LastIndexOf('/')) : null;
            Transform parent = parentPath != null ? FindOrCreate(parentPath, parentPath.Substring(parentPath.LastIndexOf('/') + 1)) : null;
            var go = new GameObject(leaf);
            if (parent) go.transform.SetParent(parent, false);
            return go.transform;
        }
    }
}

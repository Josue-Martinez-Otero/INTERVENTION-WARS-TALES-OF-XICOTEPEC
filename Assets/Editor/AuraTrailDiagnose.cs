using System.Text;
using Unity.AI.Navigation;
using UnityEngine;
using UnityEngine.AI;

namespace InterventionWars.EditorTools
{
    /// <summary>Sonda temporal: por qué el NavMesh parte las rutas del nivel.</summary>
    public static class AuraTrailDiagnose
    {
        private static readonly string[][] Chains1 =
        {
            new[] { "TP_BaseAliada", "TP_ZonaEmboscada" },
            new[] { "TP_ZonaEmboscada", "TP_Inhibidor_01" },
            new[] { "TP_ZonaEmboscada", "TP_Inhibidor_03" },
            new[] { "TP_BaseAliada", "TP_Inhibidor_02" }
        };

        private static readonly string[][] Chains2 =
        {
            new[] { "TP_BaseAliada", "TP_TrochaHorquilla" },
            new[] { "TP_TrochaHorquilla", "TP_TrochaBajada" },
            new[] { "TP_TrochaBajada", "TP_FinTrocha" }
        };

        private static readonly string[][] Chains3 =
        {
            new[] { "TP_BaseAliada", "TP_TrochaTerraza" },
            new[] { "TP_TrochaTerraza", "TP_TrochaGiro" },
            new[] { "TP_TrochaGiro", "TP_TrochaFranja" },
            new[] { "TP_TrochaFranja", "TP_FaldaBastion" },
            new[] { "TP_FaldaBastion", "TP_MesetaBastion" },
            new[] { "TP_MesetaBastion", "TP_CimaCeiba" }
        };

        public static void Diagnose1() => Run(Chains1);
        public static void Diagnose2() => Run(Chains2);
        public static void Diagnose3() => Run(Chains3);

        public static void Map1() => Map();

        /// <summary>Mapa ASCII de lo caminable del nivel actual (fila 0 = sur, columnas = oeste->este).</summary>
        private static void Map()
        {
            var sb = new StringBuilder();
            if (!Application.isPlaying) { Debug.Log("[DIAG] solo en Play Mode"); return; }
            var terrain = Terrain.activeTerrain;
            if (!terrain) { Debug.Log("[DIAG] sin terrain"); return; }

            Vector3 origin = terrain.transform.position;
            Vector3 size = terrain.terrainData.size;
            const float step = 15f;
            int cols = Mathf.FloorToInt(size.x / step) + 1;
            int rows = Mathf.FloorToInt(size.z / step) + 1;

            var grid = new char[rows, cols];
            int walkable = 0;
            for (int row = 0; row < rows; row++)
            {
                float wz = origin.z + row * step;
                for (int col = 0; col < cols; col++)
                {
                    float wx = origin.x + col * step;
                    var probe = new Vector3(wx, terrain.SampleHeight(new Vector3(wx, 0f, wz)) + 2f, wz);
                    bool ok = NavMesh.SamplePosition(probe, out _, 6f, NavMesh.AllAreas);
                    grid[row, col] = ok ? '.' : ' ';
                    if (ok) walkable++;
                }
            }

            sb.AppendLine($"[DIAG] mapa caminable paso {step} m ({cols}x{rows}) caminable={walkable} celdas");
            foreach (var t in Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (!t.name.StartsWith("TP_")) continue;
                int col = Mathf.Clamp(Mathf.RoundToInt((t.position.x - origin.x) / step), 0, cols - 1);
                int row = Mathf.Clamp(Mathf.RoundToInt((t.position.z - origin.z) / step), 0, rows - 1);
                grid[row, col] = t.name.Contains("Base") ? 'B'
                    : t.name.Contains("Inhibidor_01") ? '1'
                    : t.name.Contains("Inhibidor_02") ? '2'
                    : t.name.Contains("Inhibidor_03") ? '3'
                    : t.name.Contains("Emboscada") ? 'E'
                    : t.name.Contains("Horquilla") ? 'H'
                    : t.name.Contains("Terraza") ? 'T'
                    : t.name.Contains("Giro") ? 'G'
                    : t.name.Contains("Franja") ? 'F'
                    : t.name.Contains("Falda") ? 'f'
                    : t.name.Contains("Meseta") ? 'M'
                    : t.name.Contains("Cima") ? 'C'
                    : t.name.Contains("Bajada") ? 'b'
                    : t.name.Contains("FinTrocha") ? 'n'
                    : '*';
                sb.AppendLine($"[DIAG]   '{t.name}' -> fila {row} col {col} ({grid[row, col]})");
            }

            for (int row = rows - 1; row >= 0; row--)
            {
                var line = new StringBuilder();
                line.Append(row.ToString("D2")).Append(' ');
                for (int col = 0; col < cols; col++) line.Append(grid[row, col]);
                sb.AppendLine(line.ToString());
            }
            Debug.Log(sb.ToString());
        }

        private static void Run(string[][] chains)
        {
            var sb = new StringBuilder();
            if (!Application.isPlaying) { Debug.Log("[DIAG] solo en Play Mode"); return; }

            foreach (var chain in chains)
            {
                var a = GameObject.Find(chain[0]);
                var b = GameObject.Find(chain[1]);
                if (!a || !b) { sb.AppendLine($"[DIAG] falta {chain[0]} o {chain[1]}"); continue; }

                bool snapA = NavMesh.SamplePosition(a.transform.position, out NavMeshHit hitA, 40f, NavMesh.AllAreas);
                bool snapB = NavMesh.SamplePosition(b.transform.position, out NavMeshHit hitB, 40f, NavMesh.AllAreas);

                var path = new NavMeshPath();
                NavMesh.CalculatePath(a.transform.position, b.transform.position, NavMesh.AllAreas, path);
                Vector3 end = path.corners.Length > 0 ? path.corners[path.corners.Length - 1] : Vector3.zero;
                float gap = Vector3.Distance(end, b.transform.position);

                sb.AppendLine($"[DIAG] {chain[0]} -> {chain[1]} estado={path.status} esquinas={path.corners.Length} " +
                              $"cortaA={(snapA ? hitA.distance.ToString("F1") : "no")} cortaB={(snapB ? hitB.distance.ToString("F1") : "no")} " +
                              $"fin={end.ToString("F0")} hueco={gap:F0} m");
            }

            foreach (var modifier in Object.FindObjectsByType<NavMeshModifier>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                sb.AppendLine($"[DIAG] NavMeshModifier '{modifier.name}' area={modifier.area} overrideArea={modifier.overrideArea} " +
                              $"ignoreFromBuild={modifier.ignoreFromBuild} afectaHijos={modifier.applyToChildren} " +
                              $"pos={modifier.transform.position.ToString("F0")}");
            }

            foreach (var volume in Object.FindObjectsByType<NavMeshModifierVolume>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                sb.AppendLine($"[DIAG] Volumen '{volume.name}' area={volume.area} centro={volume.center.ToString("F0")} " +
                              $"tamano={volume.size.ToString("F0")}");

            foreach (var t in Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                string n = t.name;
                if (n.IndexOf("Agua", System.StringComparison.OrdinalIgnoreCase) < 0
                    && n.IndexOf("NoCaminable", System.StringComparison.OrdinalIgnoreCase) < 0) continue;
                var renderer = t.GetComponentInChildren<Renderer>();
                string bounds = renderer ? $"{renderer.bounds.center.ToString("F0")} / {renderer.bounds.size.ToString("F0")}" : "sin renderer";
                sb.AppendLine($"[DIAG] obstaculo '{n}' pos={t.position.ToString("F0")} bounds={bounds}");
            }

            Debug.Log(sb.ToString());
        }
    }
}

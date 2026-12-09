using System.Collections.Generic;
using InterventionWars.DebugTools;
using InterventionWars.Units;
using UnityEngine;
using UnityEngine.Rendering;

namespace InterventionWars.UI
{
    /// <summary>
    /// Realimentación táctica del jugador al estilo Halo Wars: anillo bajo cada unidad
    /// seleccionada y marca de destino que se expande en el punto donde se dio la orden
    /// (verde para mover, roja para atacar). Todo con LineRenderer; no hay sprites.
    /// </summary>
    public class TacticalFeedback : MonoBehaviour
    {
        public static TacticalFeedback Instance { get; private set; }

        [Header("Anillo de selección")]
        [SerializeField] private float ringRadius = 1.05f;
        [SerializeField] private float ringWidth = 0.07f;
        [SerializeField] private int ringSegments = 36;
        [SerializeField] private float ringHeight = 0.12f;

        [Header("Marcas de orden")]
        [SerializeField] private float markerLifetime = 0.7f;
        [SerializeField] private float markerStartRadius = 0.6f;
        [SerializeField] private float markerEndRadius = 3.2f;

        [Header("Cursor de suelo")]
        [SerializeField] private float cursorRadius = 1.7f;
        [SerializeField] private float cursorWidth = 0.13f;
        [SerializeField] private int cursorSegments = 48;
        [SerializeField] private float cursorLift = 0.3f;

        private Material allyMaterial, enemyMaterial, moveMaterial, attackMaterial;
        private LineRenderer cursor;
        private readonly Dictionary<UnitStats, LineRenderer> rings = new Dictionary<UnitStats, LineRenderer>();
        private readonly List<Marker> markers = new List<Marker>();
        private readonly List<UnitStats> selection = new List<UnitStats>();

        private class Marker
        {
            public GameObject go;
            public LineRenderer line;
            public Vector3 position;
            public float born;
            public Color color;
        }

        private void Awake()
        {
            if (Instance && Instance != this) { Destroy(this); return; }
            Instance = this;
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
            ClearRings();
        }

        // -------------------------------------------------------------- SELECCIÓN
        /// <summary>Reconstruye los anillos de la selección actual.</summary>
        public void ShowSelection(IReadOnlyList<UnitStats> units)
        {
            selection.Clear();
            if (units != null)
                for (int i = 0; i < units.Count; i++)
                    if (units[i] && !units[i].IsDead) selection.Add(units[i]);

            var stale = new List<UnitStats>();
            foreach (var pair in rings)
                if (!selection.Contains(pair.Key)) stale.Add(pair.Key);
            for (int i = 0; i < stale.Count; i++) DestroyRing(stale[i]);

            for (int i = 0; i < selection.Count; i++)
                if (!rings.ContainsKey(selection[i])) rings[selection[i]] = CreateRing(selection[i]);
        }

        public void ClearRings()
        {
            foreach (var pair in rings) if (pair.Value) Destroy(pair.Value.gameObject);
            rings.Clear();
            selection.Clear();
        }

        private LineRenderer CreateRing(UnitStats unit)
        {
            var go = new GameObject($"Ring_{unit.name}");
            go.transform.SetParent(transform, false);

            var line = go.AddComponent<LineRenderer>();
            line.useWorldSpace = true;
            line.loop = true;
            line.positionCount = Mathf.Max(8, ringSegments);
            line.widthMultiplier = ringWidth;
            line.numCapVertices = 2;
            line.shadowCastingMode = ShadowCastingMode.Off;
            line.receiveShadows = false;

            line.material = unit.Faction == Faction.Coalition ? AllyMaterial : EnemyMaterial;
            return line;
        }

        private Material AllyMaterial =>
            allyMaterial ? allyMaterial : allyMaterial = DebugVisuals.CreateTransparentMaterial(new Color(0.4f, 1f, 0.6f, 0.95f));

        private Material EnemyMaterial =>
            enemyMaterial ? enemyMaterial : enemyMaterial = DebugVisuals.CreateTransparentMaterial(new Color(1f, 0.35f, 0.3f, 0.95f));

        private void DestroyRing(UnitStats unit)
        {
            if (!rings.TryGetValue(unit, out var line)) return;
            if (line) Destroy(line.gameObject);
            rings.Remove(unit);
        }

        // ----------------------------------------------------------------- MARCAS
        /// <summary>Marca de orden en el mundo (mover o atacar).</summary>
        public void SpawnMarker(Vector3 point, bool attack)
        {
            var go = new GameObject(attack ? "Marker_Attack" : "Marker_Move");
            go.transform.SetParent(transform, false);

            var line = go.AddComponent<LineRenderer>();
            line.useWorldSpace = false;
            line.loop = true;
            line.positionCount = 36;
            line.widthMultiplier = 0.09f;
            line.numCapVertices = 2;
            line.shadowCastingMode = ShadowCastingMode.Off;
            line.receiveShadows = false;

            var color = attack ? new Color(1f, 0.35f, 0.28f, 0.95f) : new Color(0.45f, 1f, 0.7f, 0.95f);
            line.material = attack ? AttackMaterial : MoveMaterial;
            line.startColor = line.endColor = color;

            markers.Add(new Marker
            {
                go = go,
                line = line,
                position = point + Vector3.up * 0.15f,
                born = Time.time,
                color = color
            });
        }

        // ----------------------------------------------------------------- CURSOR
        /// <summary>
        /// Cursor de suelo estilo Halo Wars: un anillo pegado al terreno que sigue al puntero.
        /// Verde si el clic mueve, rojo si el clic ataca al Ascendido señalado.
        /// </summary>
        public void SetCursor(Vector3 point, bool attack, bool visible)
        {
            if (!cursor)
            {
                if (!visible) return;
                var go = new GameObject("OrderCursor");
                go.transform.SetParent(transform, false);

                cursor = go.AddComponent<LineRenderer>();
                cursor.useWorldSpace = true;
                cursor.loop = true;
                cursor.positionCount = Mathf.Max(24, cursorSegments);
                cursor.widthMultiplier = cursorWidth;
                cursor.numCapVertices = 2;
                cursor.shadowCastingMode = ShadowCastingMode.Off;
                cursor.receiveShadows = false;
            }

            cursor.enabled = visible;
            if (!visible) return;

            cursor.material = attack ? AttackMaterial : MoveMaterial;
            var color = attack ? new Color(1f, 0.35f, 0.28f, 0.95f) : new Color(0.45f, 1f, 0.7f, 0.95f);
            cursor.startColor = cursor.endColor = color;
            DrawGroundRing(cursor, point, attack ? cursorRadius * 0.75f : cursorRadius);
        }

        /// <summary>Anillo proyectado: cada vértice se apoya en la altura real del terreno.</summary>
        private void DrawGroundRing(LineRenderer line, Vector3 center, float radius)
        {
            int count = line.positionCount;
            var terrain = Terrain.activeTerrain;
            float baseY = center.y;

            for (int i = 0; i < count; i++)
            {
                float angle = (i / (float)count) * Mathf.PI * 2f;
                var p = new Vector3(center.x + Mathf.Cos(angle) * radius, 0f, center.z + Mathf.Sin(angle) * radius);
                p.y = terrain ? terrain.SampleHeight(p) + terrain.transform.position.y + cursorLift : baseY + cursorLift;
                line.SetPosition(i, p);
            }
        }

        private Material MoveMaterial =>
            moveMaterial ? moveMaterial : moveMaterial = DebugVisuals.CreateTransparentMaterial(new Color(0.45f, 1f, 0.7f, 0.95f));

        private Material AttackMaterial =>
            attackMaterial ? attackMaterial : attackMaterial = DebugVisuals.CreateTransparentMaterial(new Color(1f, 0.35f, 0.28f, 0.95f));

        // ----------------------------------------------------------------- UPDATE
        private void LateUpdate()
        {
            foreach (var pair in rings)
            {
                var unit = pair.Key;
                var line = pair.Value;
                if (!line) continue;

                if (!unit || unit.IsDead)
                {
                    line.enabled = false;
                    continue;
                }

                line.enabled = true;
                DrawCircle(line, unit.transform.position + Vector3.up * ringHeight, ringRadius, false);
            }

            for (int i = markers.Count - 1; i >= 0; i--)
            {
                var marker = markers[i];
                float t = (Time.time - marker.born) / Mathf.Max(0.01f, markerLifetime);
                if (t >= 1f || !marker.line)
                {
                    if (marker.go) Destroy(marker.go);
                    markers.RemoveAt(i);
                    continue;
                }

                if (marker.go) marker.go.transform.position = marker.position;
                DrawCircle(marker.line, Vector3.zero, Mathf.Lerp(markerStartRadius, markerEndRadius, t), true);

                var color = marker.color;
                color.a = Mathf.Lerp(0.95f, 0f, t);
                marker.line.startColor = marker.line.endColor = color;
            }
        }

        private void DrawCircle(LineRenderer line, Vector3 center, float radius, bool localSpace)
        {
            int count = line.positionCount;
            for (int i = 0; i < count; i++)
            {
                float angle = (i / (float)count) * Mathf.PI * 2f;
                var offset = new Vector3(Mathf.Cos(angle) * radius, 0f, Mathf.Sin(angle) * radius);
                line.SetPosition(i, localSpace ? offset : center + offset);
            }
        }
    }
}

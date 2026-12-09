using System.Collections.Generic;
using InterventionWars.DebugTools;
using UnityEngine;
using UnityEngine.AI;

namespace InterventionWars.Units
{
    /// <summary>
    /// GDD §5.3: patrulla por waypoints con cono de visión. Si detecta tropas de La Coalición fuera de cobertura,
    /// lanza alerta y llama refuerzos en 'reinforcementRadius'. Sin waypoints actúa como guardia.
    /// </summary>
    [RequireComponent(typeof(UnitStats), typeof(NavMeshAgent))]
    public class EnemyPatrol : MonoBehaviour
    {
        [SerializeField] private List<Transform> waypoints = new List<Transform>();
        [SerializeField] private float waypointWait = 2f;
        [SerializeField, Range(10f, 360f)] private float visionAngle = 90f;
        [SerializeField] private float reinforcementRadius = 25f;
        [SerializeField] private float loseTargetTime = 6f;
        [SerializeField] private float scanInterval = 0.25f;
        [SerializeField] private Color coneColor = new Color(1f, 0.15f, 0.1f, 0.22f);

        public bool IsAlerted { get; private set; }

        private UnitStats stats;
        private UnitCombat combat;
        private NavMeshAgent agent;
        private int wpIndex;
        private float waitUntil, nextScan, lastSeen;
        private Vector3 guardPosition;
        private Quaternion guardRotation;
        private Vector3? investigatePoint;
        private GameObject coneVisual;

        public void SetWaypoints(IEnumerable<Transform> points) { waypoints = new List<Transform>(points); wpIndex = 0; }
        public void SetVisionAngle(float angle) => visionAngle = angle;
        public IReadOnlyList<Transform> Waypoints => waypoints;

        private void Awake()
        {
            stats = GetComponent<UnitStats>();
            combat = GetComponent<UnitCombat>();
            agent = GetComponent<NavMeshAgent>();
            guardPosition = transform.position;
            guardRotation = transform.rotation;
        }

        private void Start() => BuildConeVisual();

        private void OnEnable() => DebugVisuals.Changed += OnDebugChanged;
        private void OnDisable() => DebugVisuals.Changed -= OnDebugChanged;
        private void OnDebugChanged(bool show) { if (coneVisual) coneVisual.SetActive(show && !stats.IsDead); }

        private float VisionRange => stats.Definition ? stats.Definition.visionRange * stats.GetMultiplier(ModifierType.Vision) : 15f;

        private void Update()
        {
            if (stats.IsDead) { if (coneVisual) coneVisual.SetActive(false); return; }
            if (stats.IsStunned) return;

            if (Time.time >= nextScan)
            {
                nextScan = Time.time + scanInterval;
                var seen = Scan();
                if (seen) { lastSeen = Time.time; if (!IsAlerted) RaiseAlert(seen); else if (combat && !combat.Target) combat.SetTarget(seen); }
            }

            if (IsAlerted)
            {
                bool targetGone = !combat || !combat.Target || combat.Target.IsDead;
                if (targetGone && Time.time - lastSeen > loseTargetTime)
                {
                    IsAlerted = false;
                    if (combat) combat.ClearTarget();
                    Debug.Log($"[Patrol] {stats.DisplayName} pierde el contacto y vuelve a patrullar", this);
                    if (agent.isOnNavMesh) agent.isStopped = false;
                }
                return;
            }

            if (investigatePoint.HasValue)
            {
                if (agent.isOnNavMesh) { agent.isStopped = false; agent.SetDestination(investigatePoint.Value); }
                if (Vector3.Distance(transform.position, investigatePoint.Value) < 2.5f) investigatePoint = null;
                return;
            }

            Patrol();
        }

        private void Patrol()
        {
            if (!agent.isOnNavMesh) return;
            agent.isStopped = false;
            if (waypoints.Count == 0)
            {
                if (Vector3.Distance(transform.position, guardPosition) > 1.5f) agent.SetDestination(guardPosition);
                else transform.rotation = Quaternion.RotateTowards(transform.rotation, guardRotation, 90f * Time.deltaTime);
                return;
            }
            if (Time.time < waitUntil) return;
            var wp = waypoints[wpIndex];
            if (!wp) { wpIndex = (wpIndex + 1) % waypoints.Count; return; }
            if (!agent.hasPath || agent.destination != wp.position) agent.SetDestination(wp.position);
            if (!agent.pathPending && agent.remainingDistance <= agent.stoppingDistance + 0.5f)
            {
                wpIndex = (wpIndex + 1) % waypoints.Count;
                waitUntil = Time.time + waypointWait;
            }
        }

        private UnitStats Scan()
        {
            UnitStats best = null; float bestD = float.MaxValue;
            Vector3 fwd = transform.forward; fwd.y = 0f;
            foreach (var u in UnitStats.All)
            {
                if (!stats.IsEnemyOf(u) || u.IsDead) continue;
                Vector3 to = u.transform.position - transform.position;
                float d = to.magnitude;
                if (d > VisionRange * u.DetectionMultiplier) continue;
                to.y = 0f;
                if (visionAngle < 360f && Vector3.Angle(fwd, to) > visionAngle * 0.5f && d > 3f) continue;
                if (d < bestD) { bestD = d; best = u; }
            }
            return best;
        }

        public void RaiseAlert(UnitStats intruder)
        {
            if (!intruder || stats.IsDead) return;
            lastSeen = Time.time;
            investigatePoint = null;
            if (combat) combat.SetTarget(intruder);
            if (IsAlerted) return;
            IsAlerted = true;
            Debug.Log($"[Patrol] ¡ALERTA! {stats.DisplayName} detecta a {intruder.DisplayName}; llamando refuerzos ({reinforcementRadius} m)", this);
            foreach (var u in UnitStats.All)
            {
                if (u == stats || u.IsDead || u.Faction != stats.Faction) continue;
                if (Vector3.Distance(u.transform.position, transform.position) > reinforcementRadius) continue;
                var p = u.GetComponent<EnemyPatrol>();
                if (p && !p.IsAlerted) p.RaiseAlert(intruder);
            }
        }

        public void Investigate(Vector3 point)
        {
            if (IsAlerted) return;
            investigatePoint = point;
            Debug.Log($"[Patrol] {stats.DisplayName} investiga una distracción en {point}", this);
        }

        private void BuildConeVisual()
        {
            coneVisual = new GameObject("VisionCone");
            coneVisual.transform.SetParent(transform, false);
            coneVisual.transform.localPosition = Vector3.up * 0.15f;
            var mf = coneVisual.AddComponent<MeshFilter>();
            var mr = coneVisual.AddComponent<MeshRenderer>();
            mr.sharedMaterial = DebugVisuals.CreateTransparentMaterial(coneColor);
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

            float range = VisionRange / Mathf.Max(0.01f, transform.lossyScale.x);
            int segments = Mathf.Max(8, Mathf.CeilToInt(visionAngle / 6f));
            var verts = new Vector3[segments + 2];
            var tris = new int[segments * 3];
            verts[0] = Vector3.zero;
            for (int i = 0; i <= segments; i++)
            {
                float ang = (-visionAngle * 0.5f + visionAngle * i / segments) * Mathf.Deg2Rad;
                verts[i + 1] = new Vector3(Mathf.Sin(ang), 0f, Mathf.Cos(ang)) * range;
            }
            for (int i = 0; i < segments; i++) { tris[i * 3] = 0; tris[i * 3 + 1] = i + 1; tris[i * 3 + 2] = i + 2; }
            var mesh = new Mesh { name = "VisionConeMesh", vertices = verts, triangles = tris };
            mesh.RecalculateNormals();
            mf.sharedMesh = mesh;
            coneVisual.SetActive(DebugVisuals.ShowRanges);
        }

        private void OnDrawGizmosSelected()
        {
            float range = Application.isPlaying ? VisionRange : 15f;
            Gizmos.color = coneColor;
            Vector3 l = Quaternion.Euler(0, -visionAngle * 0.5f, 0) * transform.forward * range;
            Vector3 r = Quaternion.Euler(0, visionAngle * 0.5f, 0) * transform.forward * range;
            Gizmos.DrawLine(transform.position, transform.position + l);
            Gizmos.DrawLine(transform.position, transform.position + r);
            for (int i = 0; i < waypoints.Count; i++)
                if (waypoints[i] && waypoints[(i + 1) % waypoints.Count])
                    Gizmos.DrawLine(waypoints[i].position, waypoints[(i + 1) % waypoints.Count].position);
        }
    }
}

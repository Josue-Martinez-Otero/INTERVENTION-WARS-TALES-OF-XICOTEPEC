using System.Collections;
using System.Collections.Generic;
using InterventionWars.CameraControl;
using InterventionWars.UI;
using UnityEngine;
using UnityEngine.AI;

namespace InterventionWars.Units
{
    /// <summary>
    /// Avatar del jugador al estilo Halo Wars: el héroe aparece en el punto de inicio del nivel
    /// con su destacamento desplegado en formación, la cámara lo encuadra al arrancar y los
    /// aliados lo siguen cuando se quedan atrás. Así siempre se avanza en grupo.
    /// </summary>
    [DefaultExecutionOrder(-120)]
    public class SquadLeader : MonoBehaviour
    {
        public static SquadLeader Instance { get; private set; }

        [Header("Inicio del nivel")]
        [Tooltip("Marcador de aparición. Si se deja vacío se busca por nombre en la escena.")]
        [SerializeField] private Transform startPoint;
        [SerializeField] private string startPointName = "TP_BaseAliada";
        [SerializeField] private bool placeSquadAtStart = true;
        [SerializeField] private float formationSpacing = 2.4f;

        [Header("Seguimiento")]
        [Tooltip("Distancia a la que un aliado ocioso se considera separado del héroe.")]
        [SerializeField] private float followRadius = 9f;
        [SerializeField] private float followInterval = 0.75f;
        [SerializeField] private bool logEvents = true;

        [Header("Cámara")]
        [SerializeField] private bool focusCameraOnStart = true;

        private readonly List<UnitStats> squad = new List<UnitStats>();
        private UnitStats stats;
        private float nextFollow;

        public IReadOnlyList<UnitStats> Squad => squad;
        public bool IsAlive => stats && !stats.IsDead;

        private void Awake()
        {
            if (Instance && Instance != this) { Destroy(this); return; }
            Instance = this;
            stats = GetComponent<UnitStats>();
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        private IEnumerator Start()
        {
            // Un frame de margen: NavMeshConformer recoloca agentes y el HUD ya existe.
            yield return null;

            ResolveSquad();
            if (placeSquadAtStart) PlaceAtStart();
            if (focusCameraOnStart) FrameCamera();

            var hud = RTSHudManager.Instance;
            if (hud) hud.SelectSquad(squad);

            if (logEvents)
                Debug.Log($"[Escuadrón] '{DisplayName}' lidera {squad.Count} unidades desde {transform.position}");
        }

        private string DisplayName =>
            stats ? stats.DisplayName : name;

        // --------------------------------------------------------------- ESCUADRÓN
        private void ResolveSquad()
        {
            squad.Clear();
            if (stats && !stats.IsDead) squad.Add(stats);

            var root = transform.parent;
            if (!root) return;

            foreach (var unit in root.GetComponentsInChildren<UnitStats>(true))
            {
                if (!unit || unit == stats || unit.IsDead) continue;
                if (unit.Faction != Faction.Coalition) continue;
                squad.Add(unit);
            }
        }

        private void PlaceAtStart()
        {
            Vector3 anchor = ResolveStartPoint();
            anchor = SnapToNavMesh(anchor, 12f);

            // El héroe ocupa el centro; el resto se despliega detrás, en dos filas.
            Teleport(transform, anchor);

            int index = 0;
            for (int i = 0; i < squad.Count; i++)
            {
                var unit = squad[i];
                if (!unit || unit == stats) continue;

                int row = index / 3;
                int col = index % 3;
                Vector3 slot = anchor
                               + Vector3.right * ((col - 1) * formationSpacing)
                               - Vector3.forward * ((row + 1) * formationSpacing);
                Teleport(unit.transform, SnapToNavMesh(slot, 6f));
                index++;
            }

            if (logEvents) Debug.Log($"[Escuadrón] Desplegado en el inicio del nivel ({anchor.x:F0}, {anchor.z:F0})");
        }

        private Vector3 ResolveStartPoint()
        {
            if (startPoint) return startPoint.position;

            if (!string.IsNullOrEmpty(startPointName))
            {
                var marker = GameObject.Find(startPointName);
                if (marker)
                {
                    startPoint = marker.transform;
                    return marker.transform.position;
                }
            }

            return transform.position;
        }

        private static void Teleport(Transform target, Vector3 position)
        {
            var agent = target.GetComponent<NavMeshAgent>();
            if (agent && agent.enabled && agent.isOnNavMesh)
            {
                agent.Warp(position);
                return;
            }
            target.position = position;
        }

        private static Vector3 SnapToNavMesh(Vector3 point, float radius)
        {
            return NavMesh.SamplePosition(point, out NavMeshHit hit, radius, NavMesh.AllAreas)
                ? hit.position
                : point;
        }

        private void FrameCamera()
        {
            var camera = FindAnyObjectByType<RTSCameraController>();
            if (!camera) return;
            camera.Follow(transform);
        }

        // ------------------------------------------------------------- SEGUIMIENTO
        private void Update()
        {
            if (!IsAlive || squad.Count <= 1) return;
            if (Time.time < nextFollow) return;
            nextFollow = Time.time + followInterval;

            for (int i = 0; i < squad.Count; i++)
            {
                var unit = squad[i];
                if (!unit || unit == stats || unit.IsDead) continue;

                var combat = unit.GetComponent<UnitCombat>();
                if (combat && (combat.HasMoveCommand || (combat.Target && !combat.Target.IsDead))) continue;

                Vector3 delta = unit.transform.position - transform.position;
                if (delta.sqrMagnitude <= followRadius * followRadius) continue;

                Vector3 slot = transform.position + new Vector3(delta.x, 0f, delta.z).normalized * (followRadius * 0.55f);
                slot = SnapToNavMesh(slot, 8f);

                if (combat) combat.IssueMove(slot);
                else if (unit.TryGetComponent(out NavMeshAgent agent) && agent.isOnNavMesh) agent.SetDestination(slot);
            }
        }

        /// <summary>Vuelve a encuadrar la cámara en el héroe (tecla de recentrado).</summary>
        public void FocusCamera() => FrameCamera();
    }
}

using System;
using System.Collections.Generic;
using InterventionWars.Building;
using InterventionWars.UI;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

namespace InterventionWars.Units
{
    /// <summary>
    /// Órdenes de escuadrón al estilo Halo Wars: clic derecho sobre el terreno mueve el
    /// escuadrón seleccionado en formación, clic derecho sobre un enemigo fija ese objetivo a
    /// todo el grupo. Sin selección, la orden va al destacamento del jugador (el que sigue al
    /// héroe), de forma que siempre se puede avanzar en grupo.
    /// </summary>
    [DefaultExecutionOrder(-40)]
    public class SquadCommander : MonoBehaviour
    {
        public static SquadCommander Instance { get; private set; }

        [Header("Formación")]
        [SerializeField] private float spacing = 2.4f;
        [SerializeField] private float snapRadius = 8f;
        [SerializeField] private bool logOrders = true;

        /// <summary>(punto, esAtaque)</summary>
        public event Action<Vector3, bool> OrderIssued;

        private static readonly RaycastHit[] _hits = new RaycastHit[24];

        private void Awake()
        {
            if (Instance && Instance != this) { Destroy(this); return; }
            Instance = this;
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        private void Update()
        {
            var mouse = Mouse.current;
            if (mouse == null) return;

            Vector2 pointer = mouse.position.ReadValue();
            bool overUI = (EventSystem.current && EventSystem.current.IsPointerOverGameObject())
                          || (BuildingSystem.Instance && BuildingSystem.Instance.IsPlacing);

            // Cursor de suelo: el anillo que sigue al puntero y anuncia qué hará el clic.
            if (TacticalFeedback.Instance)
            {
                if (!overUI && TryResolveOrderTarget(pointer, out Vector3 hoverPoint, out UnitStats hoverTarget))
                    TacticalFeedback.Instance.SetCursor(hoverPoint, hoverTarget != null, true);
                else
                    TacticalFeedback.Instance.SetCursor(Vector3.zero, false, false);
            }

            if (overUI) return;
            if (!mouse.rightButton.wasPressedThisFrame) return;

            IssueOrderAt(pointer);
        }

        /// <summary>
        /// Resuelve qué hay bajo el puntero: el Ascendido si se apunta a uno, si no el punto de
        /// suelo más cercano sobre el NavMesh. Lo comparten el cursor de suelo y la orden, para
        /// que el anillo enseñe exactamente lo que va a pasar al hacer clic.
        /// Los triggers se ignoran: los volúmenes de niebla (FogZone) tienen BoxCollider trigger y
        /// si no, la orden se resolvía contra la cara del volumen en vez de contra el terreno.
        /// </summary>
        public bool TryResolveOrderTarget(Vector2 screenPoint, out Vector3 point, out UnitStats target)
        {
            point = Vector3.zero;
            target = null;

            var cam = Camera.main;
            if (!cam) return false;

            Ray ray = cam.ScreenPointToRay(screenPoint);

            int count = Physics.RaycastNonAlloc(ray, _hits, 4000f, ~0, QueryTriggerInteraction.Collide);
            if (count > 0)
            {
                // de más cerca a más lejos
                for (int i = 1; i < count; i++)
                {
                    var item = _hits[i];
                    int j = i - 1;
                    while (j >= 0 && _hits[j].distance > item.distance) { _hits[j + 1] = _hits[j]; j--; }
                    _hits[j + 1] = item;
                }

                // 1) Ascendido bajo el puntero (si no queda tapado por algo sólido)
                for (int i = 0; i < count; i++)
                {
                    var hit = _hits[i];
                    var unit = hit.collider.GetComponentInParent<UnitStats>();
                    if (unit && !unit.IsDead && unit.Faction == Faction.Ascended)
                    {
                        target = unit;
                        point = unit.transform.position;
                        return true;
                    }
                    if (!hit.collider.isTrigger) break;
                }

                // 2) terreno: es el destino válido aunque haya un obstáculo delante
                for (int i = 0; i < count; i++)
                {
                    var hit = _hits[i];
                    if (hit.collider.isTrigger) continue;
                    if (hit.collider is TerrainCollider || hit.collider.GetComponentInParent<Terrain>())
                    {
                        point = GroundPoint(hit.point);
                        return true;
                    }
                }

                // 3) primer impacto sólido, o el trigger más cercano si no hay sólidos
                for (int i = 0; i < count; i++)
                    if (!_hits[i].collider.isTrigger)
                    {
                        point = GroundPoint(_hits[i].point);
                        return true;
                    }

                point = GroundPoint(_hits[0].point);
                return true;
            }

            // Sin impacto (cielo o fuera del terreno): se proyecta sobre el plano del foco.
            var plane = new Plane(Vector3.up, new Vector3(0f, ray.origin.y, 0f));
            if (!plane.Raycast(ray, out float enter)) return false;

            point = GroundPoint(ray.GetPoint(enter));
            return true;
        }

        /// <summary>Asienta un punto sobre la superficie del terreno y, si puede, sobre el NavMesh.</summary>
        private static Vector3 GroundPoint(Vector3 point)
        {
            var terrain = Terrain.activeTerrain;
            if (terrain)
                point.y = terrain.SampleHeight(point) + terrain.transform.position.y;

            if (NavMesh.SamplePosition(point, out NavMeshHit navHit, 4f, NavMesh.AllAreas))
                point = navHit.position;

            return point + Vector3.up * 0.05f;
        }

        /// <summary>
        /// Da la orden correspondiente al punto de pantalla: atacar si hay un Ascendido bajo el
        /// cursor, mover en formación si hay terreno. Devuelve false si no se pudo resolver.
        /// </summary>
        public bool IssueOrderAt(Vector2 screenPoint)
        {
            if (!TryResolveOrderTarget(screenPoint, out Vector3 point, out UnitStats target)) return false;

            var squad = CurrentSquad();

            if (target != null)
            {
                OrderAttack(squad, target);
                TacticalFeedback.Instance?.SpawnMarker(target.transform.position, true);
                OrderIssued?.Invoke(target.transform.position, true);
                return true;
            }

            OrderMove(squad, point);
            TacticalFeedback.Instance?.SpawnMarker(point, false);
            OrderIssued?.Invoke(point, false);
            return true;
        }

        /// <summary>Unidades que reciben la orden: la selección del HUD o el destacamento del héroe.</summary>
        private List<UnitStats> CurrentSquad()
        {
            var result = new List<UnitStats>();

            var hud = RTSHudManager.Instance;
            if (hud && hud.Squad != null)
                for (int i = 0; i < hud.Squad.Count; i++)
                    if (hud.Squad[i] && !hud.Squad[i].IsDead) result.Add(hud.Squad[i]);

            if (result.Count > 0) return result;

            foreach (var unit in UnitStats.All)
                if (unit && !unit.IsDead && unit.Faction == Faction.Coalition && IsSquadMember(unit))
                    result.Add(unit);

            return result;
        }

        private bool IsSquadMember(UnitStats unit)
        {
            var leader = SquadLeader.Instance;
            if (!leader || !leader.transform.parent) return unit.Role == UnitRole.Hero;
            return unit.transform.IsChildOf(leader.transform.parent);
        }

        // ------------------------------------------------------------------ ORDEN
        private void OrderMove(List<UnitStats> units, Vector3 center)
        {
            if (units.Count == 0) return;

            var cam = Camera.main;
            Vector3 forward = cam ? Vector3.ProjectOnPlane(cam.transform.forward, Vector3.up).normalized : Vector3.forward;
            if (forward.sqrMagnitude < 0.01f) forward = Vector3.forward;
            Vector3 right = Vector3.Cross(Vector3.up, forward);

            int columns = Mathf.CeilToInt(Mathf.Sqrt(units.Count));
            for (int i = 0; i < units.Count; i++)
            {
                var unit = units[i];
                if (!unit || unit.IsDead) continue;

                int row = i / columns;
                int col = i % columns;
                Vector3 offset = right * ((col - (columns - 1) * 0.5f) * spacing) - forward * (row * spacing * 0.9f);
                Vector3 slot = center + offset;

                if (NavMesh.SamplePosition(slot, out NavMeshHit navHit, snapRadius, NavMesh.AllAreas))
                    slot = navHit.position + Vector3.up * 0.05f;
                else
                    slot = center;

                var combat = unit.GetComponent<UnitCombat>();
                if (combat) combat.IssueMove(slot);
                else if (unit.TryGetComponent(out NavMeshAgent agent) && agent.isOnNavMesh) agent.SetDestination(slot);
            }

            if (logOrders)
                Debug.Log($"[Órdenes] MOVER {units.Count} unidades a ({center.x:F0}, {center.z:F0})");
        }

        private void OrderAttack(List<UnitStats> units, UnitStats target)
        {
            if (units.Count == 0 || !target) return;

            for (int i = 0; i < units.Count; i++)
            {
                var unit = units[i];
                if (!unit || unit.IsDead) continue;
                var combat = unit.GetComponent<UnitCombat>();
                if (combat) combat.SetTarget(target);
            }

            if (logOrders)
                Debug.Log($"[Órdenes] ATACAR {target.DisplayName} con {units.Count} unidades");
        }

        /// <summary>Atajo de teclado: detiene el escuadrón seleccionado en el sitio.</summary>
        public void HoldPosition()
        {
            var squad = CurrentSquad();
            for (int i = 0; i < squad.Count; i++)
            {
                var unit = squad[i];
                if (!unit || unit.IsDead) continue;
                var combat = unit.GetComponent<UnitCombat>();
                if (combat) combat.ClearTarget();
                if (unit.TryGetComponent(out NavMeshAgent agent) && agent.isOnNavMesh) agent.ResetPath();
            }
        }
    }
}

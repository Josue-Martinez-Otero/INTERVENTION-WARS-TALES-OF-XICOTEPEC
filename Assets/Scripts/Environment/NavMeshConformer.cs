using System.Collections.Generic;
using InterventionWars.Units;
using UnityEngine;
using UnityEngine.AI;

namespace InterventionWars.Environment
{
    /// <summary>
    /// Ajusta al NavMesh horneado lo que se autoro fuera de el: agentes que no pudieron
    /// registrarse al instanciarse (quedan congelados y los arrastra la gravedad) y
    /// waypoints de patrulla sobre laderas no navegables.
    /// Corre en Start, cuando el NavMeshSurface ya ha cargado su malla y antes del primer Update.
    /// </summary>
    [DefaultExecutionOrder(-200)]
    public class NavMeshConformer : MonoBehaviour
    {
        [Tooltip("Radio de busqueda para recolocar un agente que no esta sobre el NavMesh.")]
        [SerializeField] private float agentSnapRadius = 40f;

        [Tooltip("Radio de busqueda para proyectar un waypoint de patrulla sobre el NavMesh.")]
        [SerializeField] private float waypointSnapRadius = 60f;

        [Tooltip("Waypoints mas cercanos que esto entre si se consideran duplicados y se descartan.")]
        [SerializeField] private float waypointDedupeDistance = 8f;

        [SerializeField] private bool logResults = true;

        private void Start() => Conform();

        public void Conform()
        {
            int fixedAgents = 0, movedWaypoints = 0, droppedWaypoints = 0;

            // 1) Agentes que no llegaron a registrarse en el NavMesh.
            foreach (var unit in FindObjectsByType<UnitStats>(FindObjectsInactive.Exclude))
            {
                if (!unit) continue;
                var agent = unit.GetComponent<NavMeshAgent>();
                if (!agent || !agent.enabled || agent.isOnNavMesh) continue;
                if (!NavMesh.SamplePosition(unit.transform.position, out NavMeshHit hit, agentSnapRadius, NavMesh.AllAreas))
                {
                    if (logResults)
                        Debug.LogWarning($"[NavMeshConformer] {unit.name} no tiene NavMesh en {agentSnapRadius} m: se queda fuera.", unit);
                    continue;
                }

                agent.enabled = false;
                var body = unit.GetComponent<Rigidbody>();
                if (body)
                {
                    body.linearVelocity = Vector3.zero;
                    body.angularVelocity = Vector3.zero;
                    body.position = hit.position;
                }
                unit.transform.position = hit.position;
                agent.enabled = true;
                if (!agent.isOnNavMesh) agent.Warp(hit.position);
                fixedAgents++;
            }

            // 2) Waypoints de patrulla que caen fuera de la zona navegable.
            foreach (var patrol in FindObjectsByType<EnemyPatrol>(FindObjectsInactive.Exclude))
            {
                if (!patrol) continue;
                var route = patrol.Waypoints;
                if (route == null || route.Count == 0) continue;

                var kept = new List<Transform>(route.Count);
                foreach (var waypoint in route)
                {
                    if (!waypoint) continue;
                    if (!NavMesh.SamplePosition(waypoint.position, out NavMeshHit hit, waypointSnapRadius, NavMesh.AllAreas))
                    {
                        droppedWaypoints++;
                        continue;
                    }
                    if (Vector3.Distance(hit.position, waypoint.position) > 0.05f)
                    {
                        waypoint.position = hit.position;
                        movedWaypoints++;
                    }

                    bool duplicate = false;
                    foreach (var k in kept)
                        if (Vector3.Distance(k.position, waypoint.position) < waypointDedupeDistance) { duplicate = true; break; }
                    if (duplicate) { droppedWaypoints++; continue; }
                    kept.Add(waypoint);
                }

                if (kept.Count != route.Count) patrol.SetWaypoints(kept);

                if (logResults)
                    Debug.Log($"[NavMeshConformer] {patrol.name}: waypoints {route.Count} -> {kept.Count}", patrol);
            }

            if (logResults)
                Debug.Log($"[NavMeshConformer] agentes recolocados={fixedAgents} waypoints ajustados={movedWaypoints} descartados={droppedWaypoints}");
        }
    }
}

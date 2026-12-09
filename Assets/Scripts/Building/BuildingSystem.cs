using System;
using System.Collections.Generic;
using InterventionWars.DebugTools;
using InterventionWars.Economy;
using InterventionWars.Units;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

namespace InterventionWars.Building
{
    /// <summary>
    /// GDD §01/§03: colocación de estructuras con fantasma verde/rojo. Valida terreno
    /// (NavMesh + pendiente), solapes y el radio de construcción del Centro de Mando.
    /// Cobra en <see cref="ResourceManager"/> y deja la estructura en construcción.
    /// </summary>
    public class BuildingSystem : MonoBehaviour
    {
        public static BuildingSystem Instance { get; private set; }

        [Header("Catálogo (prefabs con BuildableStructure)")]
        [SerializeField] private GameObject[] catalog;

        [Header("Reglas de colocación")]
        [SerializeField] private LayerMask groundMask = ~0;
        [SerializeField] private float maxSlope = 32f;
        [SerializeField] private float maxPlaceDistance = 500f;
        [SerializeField] private bool requireCommandCenterRadius = true;
        [SerializeField] private float structureFootprint = 6f;
        [SerializeField] private Transform structuresRoot;
        [SerializeField] private bool logEvents = true;

        public bool IsPlacing => ghost != null;
        public BuildableStructure Ghost => ghost;
        public IReadOnlyList<GameObject> Catalog => catalog;
        public bool LastPlacementValid { get; private set; }

        public event Action Changed;

        private GameObject ghostPrefab;
        private BuildableStructure ghost;
        private Camera cam;
        private float nextStatusLog;

        private void Awake()
        {
            if (Instance && Instance != this) { Destroy(gameObject); return; }
            Instance = this;
        }

        private void OnDestroy() { if (Instance == this) Instance = null; }

        private void Start()
        {
            cam = Camera.main;
            if (logEvents) Debug.Log($"[Building] Sistema listo. Catálogo={CatalogCount()}");
        }

        public int CatalogCount() => catalog == null ? 0 : catalog.Length;

        public string CatalogName(int index)
        {
            if (catalog == null || index < 0 || index >= catalog.Length || !catalog[index]) return null;
            var s = catalog[index].GetComponent<BuildableStructure>();
            return s ? s.DisplayName : catalog[index].name;
        }

        public bool BeginPlacement(int index)
        {
            if (catalog == null || index < 0 || index >= catalog.Length || !catalog[index]) return false;
            return BeginPlacement(catalog[index]);
        }

        public bool BeginPlacement(GameObject prefab)
        {
            if (!prefab) return false;
            CancelPlacement();

            ghostPrefab = prefab;
            var go = Instantiate(prefab);
            go.name = prefab.name + " (fantasma)";
            ghost = go.GetComponent<BuildableStructure>();
            if (!ghost)
            {
                Debug.LogWarning($"[Building] El prefab '{prefab.name}' no tiene BuildableStructure");
                Destroy(go);
                ghostPrefab = null;
                return false;
            }
            ghost.MarkAsGhost();
            foreach (var c in go.GetComponentsInChildren<Collider>(true)) c.enabled = false;
            ghost.SetGhostView(false);

            if (logEvents) Debug.Log($"[Building] Colocando '{ghost.DisplayName}': clic izq. confirma, clic der./Esc cancela");
            Changed?.Invoke();
            return true;
        }

        public void CancelPlacement()
        {
            if (ghost) Destroy(ghost.gameObject);
            ghost = null;
            ghostPrefab = null;
            Changed?.Invoke();
        }

        private void Update()
        {
            if (!IsPlacing) return;
            if (!cam) cam = Camera.main;
            if (!cam) return;

            var kb = Keyboard.current;
            if (kb != null && kb.escapeKey.wasPressedThisFrame) { CancelPlacement(); return; }

            var mouse = Mouse.current;
            if (mouse == null) return;

            bool overUI = EventSystem.current && EventSystem.current.IsPointerOverGameObject();
            if (overUI) return;

            if (!TryGetCursorPoint(out Vector3 point)) return;

            bool valid = CanPlaceAt(point, out string reason);
            LastPlacementValid = valid;
            ghost.transform.position = point;
            ghost.SetGhostView(valid);

            if (valid && mouse.leftButton.wasPressedThisFrame)
            {
                CommitPlacement(point);
                return;
            }
            if (mouse.rightButton.wasPressedThisFrame) { CancelPlacement(); return; }

            if (!valid && logEvents && Time.time >= nextStatusLog)
            {
                nextStatusLog = Time.time + 2f;
                Debug.Log($"[Building] No se puede colocar aquí: {reason}");
            }
        }

        private bool TryGetCursorPoint(out Vector3 point)
        {
            point = Vector3.zero;
            var mouse = Mouse.current;
            if (mouse == null || !cam) return false;
            Ray ray = cam.ScreenPointToRay(mouse.position.ReadValue());
            if (!Physics.Raycast(ray, out RaycastHit hit, maxPlaceDistance, groundMask)) return false;
            point = hit.point;
            if (NavMesh.SamplePosition(point, out NavMeshHit nav, 4f, NavMesh.AllAreas)) point = nav.position;
            return true;
        }

        // ------------------------------------------------------------ VALIDACIÓN
        public bool CanPlaceAt(Vector3 point, out string reason)
        {
            reason = "ok";
            if (!ghost) { reason = "no hay fantasma activo"; return false; }

            // 1) NavMesh: el GDD exige que la estructura quepa en terreno navegable
            if (!NavMesh.SamplePosition(point, out NavMeshHit nav, 3f, NavMesh.AllAreas))
            {
                reason = "fuera del NavMesh";
                return false;
            }
            point = nav.position;

            // 2) pendiente
            var terrain = Terrain.activeTerrain;
            if (terrain)
            {
                Vector3 local = point - terrain.transform.position;
                float u = Mathf.Clamp01(local.x / terrain.terrainData.size.x);
                float v = Mathf.Clamp01(local.z / terrain.terrainData.size.z);
                float slope = terrain.terrainData.GetSteepness(u, v);
                if (slope > maxSlope)
                {
                    reason = $"pendiente {slope:F0}° > {maxSlope:F0}°";
                    return false;
                }
            }

            // 3) solape con otras estructuras
            var hits = Physics.OverlapSphere(point + Vector3.up, structureFootprint, ~0, QueryTriggerInteraction.Ignore);
            foreach (var h in hits)
            {
                if (!h || h is TerrainCollider) continue;
                var other = h.GetComponentInParent<BuildableStructure>();
                if (other && other != ghost)
                {
                    reason = $"solapa con {other.DisplayName}";
                    return false;
                }
            }

            // 4) radio de construcción del Centro de Mando
            if (requireCommandCenterRadius)
            {
                bool anyCenter = false, inRange = false;
                foreach (var s in FindObjectsByType<BuildableStructure>(FindObjectsSortMode.None))
                {
                    if (!s || s.IsGhost || s.Kind != StructureKind.CommandCenter || !s.IsOperational) continue;
                    anyCenter = true;
                    if (Vector3.Distance(s.transform.position, point) <= Mathf.Max(1f, s.BuildRadius)) { inRange = true; break; }
                }
                if (anyCenter && !inRange)
                {
                    reason = "fuera del radio del Centro de Mando";
                    return false;
                }
            }

            return true;
        }

        /// <summary>Cobra y arranca la construcción. Devuelve la estructura creada.</summary>
        public BuildableStructure CommitPlacement(Vector3 point)
        {
            if (!ghost) return null;
            if (!CanPlaceAt(point, out string reason))
            {
                if (logEvents) Debug.Log($"[Building] Colocación rechazada: {reason}");
                return null;
            }

            var prefab = ghostPrefab;
            float multiplier = CostMultiplierFor(ghost.Kind);
            ResourceCost cost = ghost.Cost.Scaled(multiplier);
            if (ResourceManager.Instance && !ResourceManager.Instance.TrySpend(cost))
            {
                if (logEvents) Debug.Log($"[Building] Sin recursos para '{ghost.DisplayName}' ({cost})");
                return null;
            }

            Vector3 spawn = point;
            Quaternion rot = ghost.transform.rotation;
            CancelPlacement();

            var go = Instantiate(prefab, spawn, rot, structuresRoot);
            go.name = prefab.name;
            var structure = go.GetComponent<BuildableStructure>();
            if (!structure) return null;

            float timeMult = TimeMultiplierFor(structure.Kind);
            structure.BeginConstruction(timeMult);

            if (logEvents)
                Debug.Log($"[Building] '{structure.DisplayName}' colocada en {spawn} por {cost} (mult. coste {multiplier:F2}, tiempo x{timeMult:F2})");
            Changed?.Invoke();
            return structure;
        }

        private float CostMultiplierFor(StructureKind kind)
        {
            var purifier = FindAnyObjectByType<WaterPurifierMinigame>();
            if (!purifier) return 1f;
            bool isDefense = kind == StructureKind.Turret || kind == StructureKind.Wall;
            return isDefense ? purifier.BuildCostMultiplier : 1f;
        }

        /// <summary>Infraestructura Rápida reduce también el tiempo de defensas (GDD §04.2).</summary>
        public float TimeMultiplierFor(StructureKind kind)
        {
            var purifier = FindAnyObjectByType<WaterPurifierMinigame>();
            if (!purifier) return 1f;
            bool isDefense = kind == StructureKind.Turret || kind == StructureKind.Wall;
            return isDefense ? purifier.BuildTimeMultiplier : 1f;
        }

        /// <summary>API directa para debug y para las pruebas de Play Mode.</summary>
        public BuildableStructure PlaceImmediate(int index, Vector3 point)
        {
            if (catalog == null || index < 0 || index >= catalog.Length) return null;
            var prefab = catalog[index];
            var probe = prefab.GetComponent<BuildableStructure>();
            if (!probe) return null;

            var cost = probe.Cost.Scaled(CostMultiplierFor(probe.Kind));
            if (ResourceManager.Instance && !ResourceManager.Instance.TrySpend(cost))
            {
                if (logEvents) Debug.Log($"[Building] Sin recursos para '{probe.DisplayName}' ({cost})");
                return null;
            }
            var go = Instantiate(prefab, point, Quaternion.identity, structuresRoot);
            var structure = go.GetComponent<BuildableStructure>();
            structure.BeginConstruction(TimeMultiplierFor(structure.Kind));
            Changed?.Invoke();
            return structure;
        }
    }
}

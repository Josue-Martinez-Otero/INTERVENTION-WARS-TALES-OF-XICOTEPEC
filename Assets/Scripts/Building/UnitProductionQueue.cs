using System;
using System.Collections.Generic;
using InterventionWars.Economy;
using InterventionWars.Units;
using UnityEngine;
using UnityEngine.AI;

namespace InterventionWars.Building
{
    [Serializable]
    public class ProductionEntry
    {
        public string displayName = "Escuadrón";
        public GameObject prefab;
        public ResourceCost cost = new ResourceCost(60f, 10f);
        public float seconds = 8f;
        public int population = 1;
    }

    /// <summary>
    /// GDD §03: cola de reclutamiento de Barracones / Taller de Blindados. Cobra al encolar,
    /// respeta población, respeta Fast Build y suelta la unidad en el punto de reunión.
    /// </summary>
    public class UnitProductionQueue : MonoBehaviour
    {
        private class Job
        {
            public ProductionEntry entry;
            public float duration;
            public float elapsed;
            public bool paid;
        }

        [SerializeField] private ProductionEntry[] entries;
        [SerializeField] private Transform rallyPoint;
        [SerializeField] private float rallyDistance = 7f;
        [SerializeField] private int maxQueue = 5;
        [SerializeField] private bool logEvents = true;

        public IReadOnlyList<ProductionEntry> Entries => entries;
        public int QueueLength => queue.Count;
        public bool IsProducing => queue.Count > 0;
        public string CurrentName => queue.Count > 0 ? queue[0].entry.displayName : "—";
        public float CurrentProgress
        {
            get
            {
                if (queue.Count == 0) return 0f;
                var j = queue[0];
                return j.duration > 0f ? Mathf.Clamp01(j.elapsed / j.duration) : 1f;
            }
        }
        public float CurrentRemaining
        {
            get
            {
                if (queue.Count == 0) return 0f;
                var j = queue[0];
                return Mathf.Max(0f, j.duration - j.elapsed);
            }
        }

        public event Action Changed;

        private readonly List<Job> queue = new List<Job>();
        private BuildableStructure structure;

        private void Awake() => structure = GetComponent<BuildableStructure>();

        public Vector3 RallyPosition
        {
            get
            {
                if (rallyPoint) return rallyPoint.position;
                Vector3 p = transform.position + transform.forward * rallyDistance;
                if (NavMesh.SamplePosition(p, out NavMeshHit hit, 12f, NavMesh.AllAreas)) p = hit.position;
                return p;
            }
        }

        public void SetRallyPoint(Vector3 worldPosition)
        {
            if (!rallyPoint)
            {
                var go = new GameObject("RallyPoint");
                go.transform.SetParent(transform.parent, true);
                rallyPoint = go.transform;
            }
            rallyPoint.position = worldPosition;
            if (logEvents) Debug.Log($"[Production] Punto de reunión de {name} -> {worldPosition}");
            Changed?.Invoke();
        }

        public string EntryName(int index) =>
            entries != null && index >= 0 && index < entries.Length && entries[index] != null
                ? entries[index].displayName
                : null;

        public bool Enqueue(int index)
        {
            if (entries == null || index < 0 || index >= entries.Length) return false;
            if (structure && !structure.IsOperational) return false;
            if (queue.Count >= maxQueue)
            {
                if (logEvents) Debug.Log($"[Production] Cola llena en {name} ({maxQueue})");
                return false;
            }

            var entry = entries[index];
            if (entry == null || !entry.prefab) return false;

            if (ResourceManager.Instance && !ResourceManager.Instance.TrySpend(entry.cost))
            {
                if (logEvents) Debug.Log($"[Production] Sin recursos para '{entry.displayName}' ({entry.cost})");
                return false;
            }
            if (ResourceManager.Instance && !ResourceManager.Instance.TryReservePopulation(entry.population))
            {
                if (ResourceManager.Instance) ResourceManager.Instance.Refund(entry.cost);
                if (logEvents) Debug.Log($"[Production] Población insuficiente para '{entry.displayName}'");
                return false;
            }

            float duration = ResourceManager.Instance ? ResourceManager.Instance.EffectiveDuration(entry.seconds) : entry.seconds;
            queue.Add(new Job { entry = entry, duration = Mathf.Max(0.1f, duration), paid = true });
            if (logEvents)
                Debug.Log($"[Production] {name}: encolado '{entry.displayName}' ({duration:F1} s, cola={queue.Count}, costo {entry.cost})");
            Changed?.Invoke();
            return true;
        }

        public void CancelCurrent()
        {
            if (queue.Count == 0) return;
            var job = queue[0];
            queue.RemoveAt(0);
            if (job.paid)
            {
                if (ResourceManager.Instance)
                {
                    ResourceManager.Instance.Refund(job.entry.cost);
                    ResourceManager.Instance.ReleasePopulation(job.entry.population);
                }
            }
            if (logEvents) Debug.Log($"[Production] {name}: cancelado '{job.entry.displayName}' (reembolsado)");
            Changed?.Invoke();
        }

        /// <summary>Simulación del panel de debug: termina al instante el primer trabajo.</summary>
        public bool ForceCompleteCurrent()
        {
            if (queue.Count == 0) return false;
            queue[0].elapsed = queue[0].duration;
            Tick(0f);
            return true;
        }

        private void Update()
        {
            if (queue.Count == 0) return;
            queue[0].elapsed += Time.deltaTime;
            if (queue[0].elapsed >= queue[0].duration) Tick(0f);
        }

        private void Tick(float _)
        {
            if (queue.Count == 0) return;
            var job = queue[0];
            if (job.elapsed < job.duration) return;

            queue.RemoveAt(0);
            SpawnUnit(job.entry);
            Changed?.Invoke();
        }

        private void SpawnUnit(ProductionEntry entry)
        {
            Vector3 spawn = RallyPosition;
            if (NavMesh.SamplePosition(spawn, out NavMeshHit hit, 15f, NavMesh.AllAreas)) spawn = hit.position;

            var go = Instantiate(entry.prefab, spawn, Quaternion.identity);
            go.name = entry.displayName + " (producido)";
            if (!go.GetComponent<UnitCombat>()) go.AddComponent<UnitCombat>();

            var stats = go.GetComponent<UnitStats>();
            if (stats)
            {
                var purifier = FindAnyObjectByType<WaterPurifierMinigame>();
                if (purifier) purifier.ApplyToUnit(stats);

                int pop = Mathf.Max(1, entry.population);
                bool released = false;
                stats.Died += _ =>
                {
                    if (released) return;
                    released = true;
                    if (ResourceManager.Instance) ResourceManager.Instance.ReleasePopulation(pop);
                };
            }

            if (logEvents)
                Debug.Log($"[Production] {name}: '{entry.displayName}' desplegado en {spawn} (cola={queue.Count})");
        }
    }
}

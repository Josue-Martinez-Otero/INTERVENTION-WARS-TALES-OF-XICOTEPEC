using System;
using InterventionWars.DebugTools;
using InterventionWars.Economy;
using InterventionWars.Units;
using UnityEngine;
using UnityEngine.AI;

namespace InterventionWars.Building
{
    public enum StructureKind { CommandCenter, Barracks, VehicleFactory, Turret, Wall, MedStation }
    public enum StructureState { Blueprint, Constructing, Operational, Destroyed }

    /// <summary>
    /// GDD §03: estructura jugable de La Coalición. Pasa por fantasma (previsualización) →
    /// construcción progresiva → operativa, y sólo al completarse activa su
    /// <see cref="NavMeshObstacle"/> (Carve) y su comportamiento (torreta, curación, cola).
    /// </summary>
    public class BuildableStructure : MonoBehaviour
    {
        [Header("Identidad")]
        [SerializeField] private string displayName = "Estructura";
        [SerializeField] private StructureKind kind = StructureKind.Barracks;

        [Header("Economía")]
        [SerializeField] private ResourceCost cost = new ResourceCost(150f, 25f);
        [SerializeField] private float buildTime = 10f;
        [SerializeField] private float maxHealth = 600f;
        [SerializeField] private float buildRadius = 0f;

        [Header("Mundo")]
        [SerializeField] private bool blocksNavMesh = true;
        [Tooltip("Estructura ya desplegada al cargar la escena (base inicial del nivel).")]
        [SerializeField] private bool deployedOnStart;
        [SerializeField] private float healPerSecond;
        [SerializeField] private float healRadius = 10f;
        [SerializeField] private Color ghostValidColor = new Color(0.25f, 1f, 0.4f, 0.35f);
        [SerializeField] private Color ghostInvalidColor = new Color(1f, 0.25f, 0.2f, 0.35f);
        [SerializeField] private bool logEvents = true;

        public string DisplayName => displayName;
        public StructureKind Kind => kind;
        public ResourceCost Cost => cost;
        public float BuildTime => buildTime;
        public float MaxHealth => maxHealth;
        public float Health { get; private set; }
        public float BuildRadius => buildRadius;
        public StructureState State { get; private set; } = StructureState.Blueprint;
        public bool IsOperational => State == StructureState.Operational;
        public bool IsGhost => ghost;
        public float HealthNormalized => maxHealth > 0f ? Mathf.Clamp01(Health / maxHealth) : 0f;
        public float BuildProgress => State == StructureState.Constructing ? Mathf.Clamp01(elapsed / Duration) : (IsOperational ? 1f : 0f);
        public float Duration => duration;

        public event Action<BuildableStructure> StateChanged;

        private Renderer[] renderers;
        private Material[][] originalMaterials;
        private Material ghostValidMaterial, ghostInvalidMaterial;
        private NavMeshObstacle obstacle;
        private TurretController turret;
        private UnitProductionQueue production;
        private Collider[] colliders;
        private bool ghost;
        private float elapsed;
        private float duration;
        private float nextHealTick;

        private static GameObject structuresRootCache;

        private void Awake()
        {
            renderers = GetComponentsInChildren<Renderer>(true);
            colliders = GetComponentsInChildren<Collider>(true);
            obstacle = GetComponent<NavMeshObstacle>();
            turret = GetComponent<TurretController>();
            production = GetComponent<UnitProductionQueue>();
            Health = maxHealth;
            duration = Mathf.Max(0.1f, buildTime);

            if (obstacle) obstacle.enabled = false;   // sólo recorta cuando está construida
            if (turret) turret.enabled = false;
            if (production) production.enabled = false;

            if (deployedOnStart)
            {
                State = StructureState.Operational;
                Health = maxHealth;
                if (blocksNavMesh && obstacle) obstacle.enabled = true;
                if (turret) turret.enabled = true;
                if (production) production.enabled = true;
            }
        }

        // -------------------------------------------------------------- GHOST / BUILD
        /// <summary>Marca la instancia como previsualización antes de que arranque su Awake.</summary>
        public void MarkAsGhost() => ghost = true;

        public void SetGhostView(bool valid)
        {
            if (!ghost) return;
            if (!ghostValidMaterial) ghostValidMaterial = DebugVisuals.CreateTransparentMaterial(ghostValidColor);
            if (!ghostInvalidMaterial) ghostInvalidMaterial = DebugVisuals.CreateTransparentMaterial(ghostInvalidColor);
            var mat = valid ? ghostValidMaterial : ghostInvalidMaterial;
            if (renderers == null) renderers = GetComponentsInChildren<Renderer>(true);
            foreach (var r in renderers)
            {
                if (!r) continue;
                var mats = new Material[r.sharedMaterials.Length];
                for (int i = 0; i < mats.Length; i++) mats[i] = mat;
                r.sharedMaterials = mats;
            }
            foreach (var c in colliders) if (c) c.enabled = false;
        }

        /// <summary>La instancia definitiva: empieza la construcción progresiva.
        /// <paramref name="timeMultiplier"/> lo aporta Infraestructura Rápida (GDD §04.2).</summary>
        public void BeginConstruction(float timeMultiplier = 1f)
        {
            ghost = false;
            if (renderers == null) renderers = GetComponentsInChildren<Renderer>(true);
            State = StructureState.Constructing;
            elapsed = 0f;
            float baseDuration = ResourceManager.Instance ? ResourceManager.Instance.EffectiveDuration(buildTime) : buildTime;
            duration = Mathf.Max(0.2f, baseDuration * Mathf.Max(0.05f, timeMultiplier));
            Health = Mathf.Max(1f, maxHealth * 0.1f);
            transform.localScale = Vector3.one * 0.85f;
            if (logEvents)
                Debug.Log($"[Building] '{displayName}' en construcción ({duration:F1} s) en {transform.position}");
            StateChanged?.Invoke(this);
        }

        private void Update()
        {
            if (ghost) return;

            if (State == StructureState.Constructing)
            {
                elapsed += Time.deltaTime;
                float t = Mathf.Clamp01(elapsed / duration);
                transform.localScale = Vector3.one * Mathf.Lerp(0.85f, 1f, t);
                Health = Mathf.Max(Health, maxHealth * Mathf.Lerp(0.1f, 1f, t));
                if (t >= 1f) Complete();
            }
            else if (IsOperational && healPerSecond > 0f && Time.time >= nextHealTick)
            {
                nextHealTick = Time.time + 1f;
                foreach (var u in UnitStats.All)
                {
                    if (!u || u.IsDead || u.Faction != Faction.Coalition) continue;
                    if (Vector3.Distance(u.transform.position, transform.position) > healRadius) continue;
                    u.Heal(healPerSecond);
                }
            }
        }

        private void Complete()
        {
            State = StructureState.Operational;
            elapsed = duration;
            Health = maxHealth;
            transform.localScale = Vector3.one;
            if (blocksNavMesh && obstacle) obstacle.enabled = true;
            if (turret) turret.enabled = true;
            if (production) production.enabled = true;
            if (logEvents)
                Debug.Log($"[Building] '{displayName}' OPERATIVA (HP {maxHealth:F0}, obstáculo NavMesh={(obstacle && obstacle.enabled)})");
            StateChanged?.Invoke(this);
        }

        public bool TakeDamage(float amount, UnitStats source = null)
        {
            if (State == StructureState.Destroyed || amount <= 0f) return false;
            Health -= amount;
            if (logEvents)
                Debug.Log($"[Building] '{displayName}' recibe {amount:F0} (HP {Mathf.Max(0f, Health):F0}/{maxHealth:F0})");
            if (Health > 0f) return false;
            Destroyed(source);
            return true;
        }

        public void DestroyStructure(UnitStats source = null) => Destroyed(source);

        private void Destroyed(UnitStats source)
        {
            State = StructureState.Destroyed;
            if (logEvents) Debug.Log($"[Building] '{displayName}' destruida por {(source ? source.DisplayName : "?")}");
            StateChanged?.Invoke(this);
            Destroy(gameObject);
        }

        public override string ToString() => $"{displayName} [{State}] {Health:F0}/{maxHealth:F0}";
    }
}

using System.Collections.Generic;
using InterventionWars.DebugTools;
using InterventionWars.Units;
using UnityEngine;

namespace InterventionWars.Environment
{
    /// <summary>
    /// GDD §05: generador de escudo de cresta. Mientras está activo regenera el escudo de las
    /// unidades de su facción que estén dentro del radio; al desactivarlo (sabotaje) la cresta
    /// deja de dar cobertura. La cúpula visible es sólo un indicador del radio.
    /// El sobreescudo que reparte por encima de MaxShield se disipa fuera de toda cobertura.
    /// </summary>
    public class ShieldGenerator : MonoBehaviour
    {
        [Header("Identidad")]
        [SerializeField] private string generatorName = "Cresta";
        [SerializeField] private Faction protectedFaction = Faction.Ascended;

        [Header("Escudo")]
        [SerializeField] private float radius = 55f;
        [SerializeField] private float shieldPerSecond = 30f;
        [Tooltip("Barrera adicional por encima de MaxShield: permite cubrir unidades con escudo base 0.")]
        [SerializeField] private float overshieldCap = 250f;
        [SerializeField] private float overshieldDecayPerSecond = 40f;
        [SerializeField] private float tickInterval = 0.5f;
        [SerializeField] private bool active = true;

        [Header("Indicador visual")]
        [SerializeField] private bool drawDome = true;
        [SerializeField] private Color domeColor = new Color(0.35f, 0.8f, 1f, 0.10f);

        [Header("Diagnóstico")]
        [SerializeField] private bool logEvents = true;
        [SerializeField] private float logInterval = 6f;

        /// <summary>Generadores activos de la escena (el sobreescudo se disipa fuera de todos).</summary>
        private static readonly List<ShieldGenerator> ActiveGenerators = new List<ShieldGenerator>();
        private static float nextGlobalTick;

        public bool IsActive => active;
        public float Radius => radius;
        public Faction ProtectedFaction => protectedFaction;
        public string GeneratorName => generatorName;
        /// <summary>Unidades protegidas en el último tick (diagnóstico y panel de debug).</summary>
        public int CoveredUnits => lastCovered;

        private Transform dome;
        private float nextTick;
        private float nextLog;
        private int lastCovered;

        private void Awake()
        {
            if (drawDome) BuildDome();
        }

        private void OnEnable()
        {
            nextTick = 0f;
            if (!ActiveGenerators.Contains(this)) ActiveGenerators.Add(this);
        }

        private void OnDisable() => ActiveGenerators.Remove(this);

        private void Update()
        {
            if (!active) return;
            if (Time.time < nextTick) return;
            nextTick = Time.time + Mathf.Max(0.05f, tickInterval);

            // Una sola pasada global de desgaste, aunque haya cuatro generadores en escena.
            if (Time.time >= nextGlobalTick)
            {
                nextGlobalTick = Time.time + Mathf.Max(0.05f, tickInterval);
                DecayOvershieldOutsideCoverage();
            }

            Tick();
        }

        private void Tick()
        {
            int covered = 0;
            float amount = shieldPerSecond * Mathf.Max(0.05f, tickInterval);

            var all = new List<UnitStats>(UnitStats.All);   // se modifica al morir una unidad
            for (int i = 0; i < all.Count; i++)
            {
                var u = all[i];
                if (!u || u.IsDead || u.Faction != protectedFaction) continue;
                if (!IsInside(transform.position, radius, u.transform.position)) continue;

                covered++;
                float cap = u.MaxShield + overshieldCap;
                if (u.CurrentShield >= cap) continue;
                u.AddShield(amount, cap);
            }

            lastCovered = covered;
            if (logEvents && covered > 0 && Time.time >= nextLog)
            {
                nextLog = Time.time + logInterval;
                Debug.Log($"[ShieldGenerator] '{generatorName}' cubriendo {covered} unidad(es) " +
                          $"+{amount:F0} escudo / {tickInterval:F1}s en r={radius:F0} m", this);
            }
        }

        /// <summary>El sobreescudo no es permanente: fuera de toda cresta se disipa hasta MaxShield.</summary>
        private void DecayOvershieldOutsideCoverage()
        {
            float amount = overshieldDecayPerSecond * Mathf.Max(0.05f, tickInterval);
            var all = new List<UnitStats>(UnitStats.All);
            for (int i = 0; i < all.Count; i++)
            {
                var u = all[i];
                if (!u || u.IsDead || u.Faction != protectedFaction || u.CurrentShield <= u.MaxShield) continue;
                if (IsUnderAnyActiveGenerator(u.transform.position)) continue;
                u.DrainOvershield(amount);
            }
        }

        private static bool IsUnderAnyActiveGenerator(Vector3 p)
        {
            for (int i = 0; i < ActiveGenerators.Count; i++)
            {
                var g = ActiveGenerators[i];
                if (!g || !g.active) continue;
                if (IsInside(g.transform.position, g.radius, p)) return true;
            }
            return false;
        }

        private static bool IsInside(Vector3 center, float r, Vector3 p)
            => (p - center).sqrMagnitude <= r * r;

        /// <summary>Sabotaje del jugador: apaga el generador y su cúpula.</summary>
        public void SetActive(bool value)
        {
            active = value;
            if (dome) dome.gameObject.SetActive(value);
            if (logEvents) Debug.Log($"[ShieldGenerator] '{generatorName}' activo={value}", this);
        }

        public void Configure(string nombre, Faction faction, float nuevoRadio, float escudoPorSegundo)
        {
            generatorName = nombre;
            protectedFaction = faction;
            radius = nuevoRadio;
            shieldPerSecond = escudoPorSegundo;
            if (dome) dome.localScale = Vector3.one * radius * 2f;
        }

        private void BuildDome()
        {
            if (dome) return;
            var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            go.name = "Cupula_Indicador";
            var col = go.GetComponent<Collider>();
            if (col) Destroy(col);          // no debe interceptar raycast de suelo, spawn ni NavMesh
            go.transform.SetParent(transform, false);
            go.transform.localPosition = Vector3.zero;
            go.transform.localScale = Vector3.one * radius * 2f;
            var mr = go.GetComponent<MeshRenderer>();
            mr.sharedMaterial = DebugVisuals.CreateTransparentMaterial(domeColor);
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
            dome = go.transform;
        }

        private void OnDrawGizmosSelected()
        {
            Gizmos.color = active ? new Color(0.3f, 0.9f, 1f, 0.9f) : new Color(1f, 0.3f, 0.3f, 0.9f);
            Gizmos.DrawWireSphere(transform.position, radius);
        }
    }
}

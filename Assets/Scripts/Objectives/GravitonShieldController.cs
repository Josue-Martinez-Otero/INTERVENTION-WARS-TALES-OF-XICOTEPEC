using System;
using System.Collections.Generic;
using InterventionWars.DebugTools;
using InterventionWars.Environment;
using UnityEngine;

namespace InterventionWars.Objectives
{
    /// <summary>
    /// GDD §04.3 (Nivel 3): Escudo de Gravitones del Pretoriano. Cuatro generadores
    /// perimetrales aportan 25 % de integridad cada uno. Al caer todos la cúpula colapsa
    /// y se habilita el asalto final.
    /// </summary>
    public class GravitonShieldController : MonoBehaviour
    {
        [Header("Generadores (4)")]
        [SerializeField] private List<ShieldGenerator> generators = new List<ShieldGenerator>();

        [Header("Cúpula")]
        [SerializeField] private Transform dome;
        [SerializeField] private bool buildDomeIfMissing = true;
        [SerializeField] private float domeRadius = 120f;
        [SerializeField] private Color domeColor = new Color(0.55f, 0.35f, 1f, 0.12f);

        [Header("Diagnóstico")]
        [SerializeField] private bool logEvents = true;

        public IReadOnlyList<ShieldGenerator> Generators => generators;
        public int TotalGenerators => generators.Count;
        public int ActiveGenerators { get; private set; }
        public int DestroyedGenerators => Mathf.Max(0, TotalGenerators - ActiveGenerators);
        /// <summary>1 = intacto, 0 = colapsado.</summary>
        public float Integrity => TotalGenerators > 0 ? (float)ActiveGenerators / TotalGenerators : 0f;
        public bool IsCollapsed => ActiveGenerators <= 0;

        public event Action<GravitonShieldController> IntegrityChanged;
        public event Action<GravitonShieldController> Collapsed;

        private float initialDomeScale;

        private void Awake()
        {
            if (buildDomeIfMissing && !dome) BuildDome();
            if (dome) initialDomeScale = dome.localScale.x;
        }

        private void Start()
        {
            ActiveGenerators = CountActive();
            if (logEvents)
                Debug.Log($"[Graviton] Escudo al {Integrity:P0} ({ActiveGenerators}/{TotalGenerators} generadores)");
            ApplyDomeState();
        }

        private void Update()
        {
            int active = CountActive();
            if (active == ActiveGenerators) return;

            bool wasCollapsed = IsCollapsed;
            ActiveGenerators = active;
            ApplyDomeState();
            if (logEvents)
                Debug.Log($"[Graviton] Integridad del escudo {Integrity:P0} ({ActiveGenerators}/{TotalGenerators}); radio {DomeRadiusNow:F0} m");
            IntegrityChanged?.Invoke(this);

            if (!wasCollapsed && IsCollapsed)
            {
                if (logEvents) Debug.Log("[Graviton] ¡CÚPULA COLAPSADA! Asalto final habilitado");
                Collapsed?.Invoke(this);
            }
        }

        private int CountActive()
        {
            int n = 0;
            for (int i = 0; i < generators.Count; i++)
            {
                var g = generators[i];
                if (!g) continue;
                if (g.IsActive) n++;
            }
            return n;
        }

        private float DomeRadiusNow => domeRadius * Mathf.Lerp(0.15f, 1f, Integrity);

        private void ApplyDomeState()
        {
            if (!dome) return;
            bool visible = !IsCollapsed;
            if (dome.gameObject.activeSelf != visible) dome.gameObject.SetActive(visible);
            if (!visible) return;
            float scale = initialDomeScale > 0.001f ? initialDomeScale : domeRadius * 2f;
            dome.localScale = Vector3.one * scale * Mathf.Lerp(0.15f, 1f, Integrity);
        }

        /// <summary>Destruye/sabotea un generador por índice (el escudo pierde 25 %).</summary>
        public bool DestroyGenerator(int index)
        {
            if (index < 0 || index >= generators.Count) return false;
            var g = generators[index];
            if (!g || !g.IsActive) return false;
            g.SetActive(false);
            if (logEvents)
                Debug.Log($"[Graviton] Generador '{g.GeneratorName}' destruido -> integridad restante {(ActiveGenerators - 1f) / Mathf.Max(1, TotalGenerators):P0}");
            return true;
        }

        /// <summary>GDD §06: simula la caída del siguiente generador en pie.</summary>
        public bool DestroyNextGenerator()
        {
            for (int i = 0; i < generators.Count; i++)
                if (generators[i] && generators[i].IsActive) return DestroyGenerator(i);
            return false;
        }

        public void SetGenerators(IEnumerable<ShieldGenerator> list)
        {
            generators.Clear();
            if (list != null) generators.AddRange(list);
            ActiveGenerators = CountActive();
        }

        private void BuildDome()
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            go.name = "CupulaGravitones";
            var col = go.GetComponent<Collider>();
            if (col) Destroy(col);
            go.transform.SetParent(transform, false);
            go.transform.localPosition = Vector3.zero;
            go.transform.localScale = Vector3.one * domeRadius * 2f;
            var mr = go.GetComponent<MeshRenderer>();
            mr.sharedMaterial = DebugVisuals.CreateTransparentMaterial(domeColor);
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
            dome = go.transform;
            initialDomeScale = dome.localScale.x;
        }

        private void OnDrawGizmosSelected()
        {
            Gizmos.color = new Color(0.6f, 0.4f, 1f, 0.7f);
            Gizmos.DrawWireSphere(transform.position, DomeRadiusNow);
        }
    }
}

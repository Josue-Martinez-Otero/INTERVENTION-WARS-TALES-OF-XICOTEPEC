using System;
using UnityEngine;

namespace InterventionWars.Economy
{
    public enum ResourceType { Supplies, Energy }

    [Serializable]
    public struct ResourceCost
    {
        public float supplies;
        public float energy;

        public ResourceCost(float supplies, float energy)
        {
            this.supplies = supplies;
            this.energy = energy;
        }

        public bool IsZero => supplies <= 0.0001f && energy <= 0.0001f;
        public ResourceCost Scaled(float factor) => new ResourceCost(supplies * factor, energy * factor);
        public override string ToString() => $"{supplies:F0} Sum / {energy:F0} Ene";
    }

    /// <summary>
    /// GDD §01/§06: gestor de Suministros / Aleaciones de Titanio, Energía y población.
    /// Única fuente de verdad de la economía; todo gasto pasa por TrySpend para poder
    /// rechazar construcción o reclutamiento sin recursos.
    /// </summary>
    public class ResourceManager : MonoBehaviour
    {
        public static ResourceManager Instance { get; private set; }

        [Header("Estado inicial")]
        [SerializeField] private float startSupplies = 600f;
        [SerializeField] private float startEnergy = 300f;
        [SerializeField] private int populationCap = 60;

        [Header("Debug")]
        [SerializeField] private bool fastBuild;
        [SerializeField] private bool logEvents = true;

        public float Supplies { get; private set; }
        public float Energy { get; private set; }
        public int PopulationUsed { get; private set; }
        public int PopulationCap => populationCap;
        public bool FastBuild => fastBuild;

        /// <summary>Duración efectiva de una construcción/entrenamiento (0.5 s con Fast Build).</summary>
        public float EffectiveDuration(float baseSeconds) => fastBuild ? 0.5f : Mathf.Max(0.1f, baseSeconds);

        public event Action Changed;
        public event Action<ResourceType> InsufficientFunds;

        private void Awake()
        {
            if (Instance && Instance != this) { Destroy(gameObject); return; }
            Instance = this;
            Supplies = startSupplies;
            Energy = startEnergy;
        }

        private void OnDestroy() { if (Instance == this) Instance = null; }

        private void Start()
        {
            if (logEvents)
                Debug.Log($"[Economy] Inicio: {Supplies:F0} Sum, {Energy:F0} Ene, población 0/{populationCap}");
            Changed?.Invoke();
        }

        public float AmountOf(ResourceType type) => type == ResourceType.Supplies ? Supplies : Energy;

        public void Add(ResourceType type, float amount)
        {
            if (amount <= 0f) return;
            if (type == ResourceType.Supplies) Supplies += amount; else Energy += amount;
            Changed?.Invoke();
        }

        public bool CanAfford(ResourceCost cost) => Supplies >= cost.supplies && Energy >= cost.energy;

        /// <summary>Gasto atómico: o paga todo, o no paga nada y avisa para el feedback del HUD.</summary>
        public bool TrySpend(ResourceCost cost)
        {
            if (cost.IsZero) return true;
            if (!CanAfford(cost))
            {
                if (cost.supplies > Supplies) InsufficientFunds?.Invoke(ResourceType.Supplies);
                else InsufficientFunds?.Invoke(ResourceType.Energy);
                if (logEvents)
                    Debug.Log($"[Economy] Recursos insuficientes: faltan {cost} (tiene {Supplies:F0} Sum / {Energy:F0} Ene)");
                return false;
            }
            Supplies -= cost.supplies;
            Energy -= cost.energy;
            Changed?.Invoke();
            return true;
        }

        public void Refund(ResourceCost cost)
        {
            Supplies += cost.supplies;
            Energy += cost.energy;
            Changed?.Invoke();
        }

        public bool TryReservePopulation(int amount)
        {
            if (amount <= 0) return true;
            if (PopulationUsed + amount > populationCap)
            {
                if (logEvents) Debug.Log($"[Economy] Población al límite ({PopulationUsed}/{populationCap})");
                return false;
            }
            PopulationUsed += amount;
            Changed?.Invoke();
            return true;
        }

        public void ReleasePopulation(int amount)
        {
            if (amount <= 0) return;
            PopulationUsed = Mathf.Max(0, PopulationUsed - amount);
            Changed?.Invoke();
        }

        // ------------------------------------------------------------- DEBUG (GDD §06)
        public void DebugInjectSupplies(float amount = 500f) { Supplies += amount; if (logEvents) Debug.Log($"[Economy] +{amount:F0} Suministros (debug)"); Changed?.Invoke(); }
        public void DebugInjectEnergy(float amount = 500f) { Energy += amount; if (logEvents) Debug.Log($"[Economy] +{amount:F0} Energía (debug)"); Changed?.Invoke(); }

        public void SetFastBuild(bool value)
        {
            fastBuild = value;
            if (logEvents) Debug.Log($"[Economy] Fast Build = {value}");
            Changed?.Invoke();
        }

        public void ToggleFastBuild() => SetFastBuild(!fastBuild);
    }
}

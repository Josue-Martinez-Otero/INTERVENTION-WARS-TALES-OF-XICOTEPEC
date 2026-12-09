using System;
using InterventionWars.Units;
using UnityEngine;

namespace InterventionWars.Economy
{
    public enum TechBranch { Armor, Ammo, Infrastructure }

    /// <summary>
    /// GDD §04.2: estación de purificación y filtrado del Nivel 2. Los contenedores de plasma
    /// recolectados se depositan aquí y el jugador los reparte entre tres ramas tecnológicas:
    /// Blindaje (resistencia), Munición perforante (daño) e Infraestructura (coste/tiempo).
    /// </summary>
    public class WaterPurifierMinigame : MonoBehaviour
    {
        [SerializeField] private string stationName = "Estación de Purificación";
        [SerializeField] private int containers;
        [SerializeField] private int maxContainers = 12;
        [SerializeField] private int levelCap = 3;

        [Header("Bonus por nivel")]
        [SerializeField] private float armorPerLevel = 0.2f;
        [SerializeField] private float ammoPerLevel = 0.2f;
        [SerializeField] private float infraPerLevel = 0.25f;

        [SerializeField] private bool logEvents = true;

        private readonly int[] levels = new int[3];
        private bool isOpen;

        public string StationName => stationName;
        public int Containers => containers;
        public int MaxContainers => maxContainers;
        public bool IsOpen => isOpen;
        public int LevelOf(TechBranch branch) => levels[(int)branch];
        public int TotalLevels => levels[0] + levels[1] + levels[2];

        public float ArmorBonus => levels[(int)TechBranch.Armor] * armorPerLevel;
        public float AmmoBonus => levels[(int)TechBranch.Ammo] * ammoPerLevel;
        /// <summary>Multiplicador de coste de defensas (Infraestructura Rápida: −25 % por nivel).</summary>
        public float BuildCostMultiplier => Mathf.Clamp(1f - levels[(int)TechBranch.Infrastructure] * infraPerLevel, 0.25f, 1f);
        public float BuildTimeMultiplier => Mathf.Clamp(1f - levels[(int)TechBranch.Infrastructure] * infraPerLevel, 0.25f, 1f);

        public event Action Changed;

        private void Start()
        {
            if (logEvents)
                Debug.Log($"[Purifier] '{stationName}' lista. Contenedores={containers}/{maxContainers}, niveles={levels[0]}/{levels[1]}/{levels[2]}");
        }

        public bool Deposit(int amount = 1)
        {
            if (amount <= 0 || containers >= maxContainers) return false;
            containers = Mathf.Min(maxContainers, containers + amount);
            if (logEvents) Debug.Log($"[Purifier] Contenedor depositado: {containers}/{maxContainers}");
            Changed?.Invoke();
            return true;
        }

        /// <summary>Consume un contenedor y sube un nivel la rama elegida.</summary>
        public bool Purify(TechBranch branch)
        {
            if (containers <= 0)
            {
                if (logEvents) Debug.Log("[Purifier] No hay contenedores purificados");
                return false;
            }
            int index = (int)branch;
            if (levels[index] >= levelCap)
            {
                if (logEvents) Debug.Log($"[Purifier] Rama {branch} ya está al máximo ({levelCap})");
                return false;
            }

            containers--;
            levels[index]++;
            if (logEvents)
                Debug.Log($"[Purifier] {branch} nivel {levels[index]}/{levelCap} (Blindaje +{ArmorBonus:P0}, Munición +{AmmoBonus:P0}, Infra coste x{BuildCostMultiplier:F2})");

            ApplyBranchToArmy(branch);
            Changed?.Invoke();
            return true;
        }

        /// <summary>Se aplica a toda la facción Coalición (y se repite al producir unidades nuevas).</summary>
        private void ApplyBranchToArmy(TechBranch branch)
        {
            foreach (var u in UnitStats.All)
            {
                if (!u || u.IsDead || u.Faction != Faction.Coalition) continue;
                ApplyToUnit(u);
            }
        }

        public void ApplyToUnit(UnitStats unit)
        {
            if (!unit || unit.IsDead) return;
            if (ArmorBonus > 0f) unit.AddModifier(ModifierType.DamageResist, ArmorBonus, 9999f);
            if (AmmoBonus > 0f) unit.AddModifier(ModifierType.Damage, AmmoBonus, 9999f);
        }

        public void Open()
        {
            isOpen = true;
            if (logEvents) Debug.Log("[Purifier] Modal de purificación abierto");
            Changed?.Invoke();
        }

        public void Close()
        {
            isOpen = false;
            Changed?.Invoke();
        }

        /// <summary>Simulación del GDD §06: llena el depósito para poder probar el reparto.</summary>
        public void DebugFill(int amount = 3)
        {
            containers = Mathf.Min(maxContainers, containers + Mathf.Max(1, amount));
            if (logEvents) Debug.Log($"[Purifier] (debug) contenedores={containers}/{maxContainers}");
            Changed?.Invoke();
        }
    }
}

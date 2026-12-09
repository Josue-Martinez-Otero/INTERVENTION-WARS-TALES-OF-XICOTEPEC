using System.Collections.Generic;
using UnityEngine;

namespace InterventionWars.Units
{
    public enum Faction { Coalition, Ascended }
    public enum UnitRole { Hero, Ally, Enemy }
    public enum DamageType { Ballistic, Thermal, Rapid, Plasma, AntiArmor, Heavy }
    public enum StealthLevel { Low, Medium, High }

    public enum AbilityEffect
    {
        AreaDamage,          // Daño en área (artillería, pasada VTOL)
        AreaHeal,            // Curación en área a lo largo de 'duration'
        AreaCombatBuff,      // +vel. ataque y +resistencia (Comando Táctico)
        AreaDamageSpeedBuff, // +daño y +velocidad (Aura de Dominio)
        AreaMoveSpeedBuff,   // +velocidad de movimiento
        AreaShield,          // Escudo temporal a aliados
        AreaStealth,         // Reduce detección de aliados cercanos
        Reveal,              // Revela unidades ocultas
        Stun,                // Aturde en área
        VisionDebuff,        // Reduce visión enemiga (Niebla de Radar)
        ArmorBreak,          // Aumenta daño recibido por el objetivo
        SpawnBarrier,        // Barrera temporal con NavMeshObstacle (Muro Aegis)
        Leap,                // Salto/embestida al objetivo con daño + aturdimiento
        SelfHeal,            // Auto-reparación
        Invulnerable,        // Invulnerabilidad temporal
        Lure,                // Atrae enemigos a la posición del lanzador
        Utility              // Prototipo sin efecto en combate (solo log)
    }

    [System.Serializable]
    public class AbilityDefinition
    {
        public string abilityName;
        [TextArea] public string description;
        public AbilityEffect effect;
        public float cooldown = 15f;
        public float radius = 8f;
        public float magnitude;
        public float duration;
        public float castRange = 20f;
        public float delay;
        public bool autoCast = true;
    }

    [CreateAssetMenu(menuName = "Intervention Wars/Unit Definition", fileName = "UD_NewUnit")]
    public class UnitDefinition : ScriptableObject
    {
        [Header("Identidad")]
        public string unitName;
        public string roleDescription;
        public Faction faction;
        public UnitRole role;

        [Header("Atributos")]
        public float maxHealth = 100f;
        public float maxShield;
        public float moveSpeed = 4f;
        public float attackRange = 15f;
        public float damage = 10f;
        public DamageType damageType;
        public float attacksPerSecond = 1f;
        [Range(0f, 1f)] public float critChance = 0.1f;
        public float critMultiplier = 1.5f;
        public float visionRange = 20f;

        [Header("Soporte")]
        public float healPerSecond;
        public float healRadius = 8f;

        [Header("Movilidad / Sigilo")]
        public StealthLevel stealth = StealthLevel.Low;
        public bool canFly;
        public float flyHeight = 2.5f;
        public float heightMeters = 1.8f;

        [Header("Habilidades e ítems")]
        public List<AbilityDefinition> abilities = new List<AbilityDefinition>();
        public List<string> items = new List<string>();

        public float StealthDetectionMultiplier
        {
            get
            {
                switch (stealth)
                {
                    case StealthLevel.High: return 0.6f;
                    case StealthLevel.Medium: return 0.85f;
                    default: return 1f;
                }
            }
        }
    }
}

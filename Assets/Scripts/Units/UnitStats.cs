using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

namespace InterventionWars.Units
{
    public enum ModifierType { AttackSpeed, MoveSpeed, Damage, DamageResist, ArmorBreak, Vision, Stealth }

    [DisallowMultipleComponent]
    public class UnitStats : MonoBehaviour
    {
        public static readonly List<UnitStats> All = new List<UnitStats>();

        [SerializeField] private UnitDefinition definition;
        [SerializeField] private float corpseLifetime = 4f;
        [SerializeField] private float stealthBreakDuration = 3f;
        [SerializeField] private bool logEvents = true;

        [Tooltip("GDD: activo mientras la unidad está en una FogAndStealthZone y no ha disparado recientemente.")]
        public bool isHiddenInFog;

        public UnitDefinition Definition => definition;
        public float CurrentHealth { get; private set; }
        public float CurrentShield { get; private set; }
        public bool IsDead { get; private set; }
        public Faction Faction => definition ? definition.faction : Faction.Coalition;
        public UnitRole Role => definition ? definition.role : UnitRole.Ally;
        public float MaxHealth => definition ? definition.maxHealth : 100f;
        public float MaxShield => definition ? definition.maxShield : 0f;
        public string DisplayName => definition ? definition.unitName : name;

        public bool IsStunned => Time.time < stunnedUntil;
        public bool IsInvulnerable => Time.time < invulnerableUntil;
        public bool IsRevealed => Time.time < revealedUntil;
        public bool IsEffectivelyHidden => isHiddenInFog && !IsRevealed;

        public event Action<UnitStats> Died;
        public event Action<UnitStats> HealthChanged;

        private struct TimedModifier { public ModifierType type; public float value; public float endTime; }

        private readonly List<TimedModifier> modifiers = new List<TimedModifier>();
        private readonly Dictionary<Component, float> fogZones = new Dictionary<Component, float>();
        private float stunnedUntil, invulnerableUntil, revealedUntil, stealthBrokenUntil;
        private NavMeshAgent agent;

        private void Awake()
        {
            agent = GetComponent<NavMeshAgent>();
            ResetStats();
        }

        private void OnEnable() { if (!All.Contains(this)) All.Add(this); }
        private void OnDisable() { All.Remove(this); }

        public void Initialize(UnitDefinition def)
        {
            definition = def;
            ResetStats();
        }

        private void ResetStats()
        {
            if (!definition)
            {
                Debug.LogWarning($"[UnitStats] {name} no tiene UnitDefinition asignada.", this);
                CurrentHealth = 100f;
                return;
            }
            CurrentHealth = definition.maxHealth;
            CurrentShield = definition.maxShield;
            IsDead = false;
            ApplyMoveSpeed();
        }

        private void Update()
        {
            if (IsDead) return;
            float now = Time.time;
            for (int i = modifiers.Count - 1; i >= 0; i--)
                if (modifiers[i].endTime <= now) modifiers.RemoveAt(i);

            bool hidden = fogZones.Count > 0 && now >= stealthBrokenUntil;
            if (hidden != isHiddenInFog)
            {
                isHiddenInFog = hidden;
                if (logEvents) Debug.Log($"[Stealth] {DisplayName} isHiddenInFog={isHiddenInFog}", this);
            }

            ApplyMoveSpeed();
            if (agent && agent.enabled && agent.isOnNavMesh) agent.isStopped = IsStunned;
        }

        private void ApplyMoveSpeed()
        {
            if (agent && definition) agent.speed = definition.moveSpeed * GetMultiplier(ModifierType.MoveSpeed);
        }

        public float SumOf(ModifierType type)
        {
            float sum = 0f;
            for (int i = 0; i < modifiers.Count; i++) if (modifiers[i].type == type) sum += modifiers[i].value;
            return sum;
        }

        public float GetMultiplier(ModifierType type) => Mathf.Max(0.05f, 1f + SumOf(type));

        public float IncomingDamageMultiplier =>
            Mathf.Clamp(1f - SumOf(ModifierType.DamageResist), 0.1f, 1f) * (1f + SumOf(ModifierType.ArmorBreak));

        /// <summary>Multiplicador aplicado al radio de detección de los enemigos que buscan a esta unidad.</summary>
        public float DetectionMultiplier
        {
            get
            {
                float m = definition ? definition.StealthDetectionMultiplier : 1f;
                m *= Mathf.Clamp(1f - SumOf(ModifierType.Stealth), 0.2f, 1f);
                if (IsEffectivelyHidden)
                {
                    float fog = 1f;
                    foreach (var kv in fogZones) fog = Mathf.Min(fog, kv.Value);
                    m *= fog;
                }
                return m;
            }
        }

        public bool IsEnemyOf(UnitStats other) => other && other != this && other.Faction != Faction;

        public void TakeDamage(float amount, UnitStats source, bool critical)
        {
            if (IsDead || IsInvulnerable || amount <= 0f) return;
            amount *= IncomingDamageMultiplier;
            float absorbed = Mathf.Min(CurrentShield, amount);
            CurrentShield -= absorbed;
            CurrentHealth -= amount - absorbed;
            if (logEvents)
                Debug.Log($"[Combat] {(source ? source.DisplayName : "?")} -> {DisplayName}: {amount:F0}{(critical ? " CRIT" : "")} (HP {Mathf.Max(0, CurrentHealth):F0}/{MaxHealth:F0}, Escudo {CurrentShield:F0})", this);
            HealthChanged?.Invoke(this);
            if (CurrentHealth <= 0f) Die(source);
        }

        public void Heal(float amount)
        {
            if (IsDead || amount <= 0f) return;
            CurrentHealth = Mathf.Min(MaxHealth, CurrentHealth + amount);
            HealthChanged?.Invoke(this);
        }

        public void AddShield(float amount)
        {
            if (IsDead) return;
            CurrentShield = Mathf.Min(MaxShield + amount, CurrentShield + amount);
            HealthChanged?.Invoke(this);
        }

        /// <summary>Escudo con tope explícito: lo usan los generadores de cresta para dar sobreescudo
        /// a unidades cuya MaxShield es 0 (GDD §05).</summary>
        public void AddShield(float amount, float hardCap)
        {
            if (IsDead || amount <= 0f) return;
            CurrentShield = Mathf.Min(hardCap, CurrentShield + amount);
            HealthChanged?.Invoke(this);
        }

        /// <summary>Consume escudo por encima de MaxShield (pérdida de cobertura de un generador).</summary>
        public void DrainOvershield(float amount)
        {
            if (IsDead || amount <= 0f || CurrentShield <= MaxShield) return;
            CurrentShield = Mathf.Max(MaxShield, CurrentShield - amount);
            HealthChanged?.Invoke(this);
        }

        public void AddModifier(ModifierType type, float value, float duration)
        {
            if (IsDead || duration <= 0f) return;
            modifiers.Add(new TimedModifier { type = type, value = value, endTime = Time.time + duration });
        }

        public void Stun(float duration)
        {
            if (IsDead || IsInvulnerable) return;
            stunnedUntil = Mathf.Max(stunnedUntil, Time.time + duration);
            if (logEvents) Debug.Log($"[Status] {DisplayName} aturdido {duration:F1}s", this);
        }

        public void SetInvulnerable(float duration) => invulnerableUntil = Mathf.Max(invulnerableUntil, Time.time + duration);
        public void Reveal(float duration) => revealedUntil = Mathf.Max(revealedUntil, Time.time + duration);

        /// <summary>Disparar rompe el sigilo durante unos segundos (GDD §04).</summary>
        public void BreakStealth()
        {
            stealthBrokenUntil = Time.time + stealthBreakDuration;
            if (isHiddenInFog)
            {
                isHiddenInFog = false;
                if (logEvents) Debug.Log($"[Stealth] {DisplayName} disparó y perdió la cobertura", this);
            }
        }

        public void EnterFogZone(Component zone, float detectionMultiplier)
        {
            fogZones[zone] = detectionMultiplier;
            if (logEvents) Debug.Log($"[Stealth] {DisplayName} entra a zona de niebla '{zone.name}'", this);
        }

        public void ExitFogZone(Component zone)
        {
            if (fogZones.Remove(zone) && logEvents)
                Debug.Log($"[Stealth] {DisplayName} sale de zona de niebla '{zone.name}'", this);
        }

        private void Die(UnitStats killer)
        {
            IsDead = true;
            CurrentHealth = 0f;
            if (logEvents) Debug.Log($"[Combat] {DisplayName} eliminado por {(killer ? killer.DisplayName : "?")}", this);
            Died?.Invoke(this);
            All.Remove(this);
            if (agent) agent.enabled = false;
            foreach (var c in GetComponents<Collider>()) c.enabled = false;
            var anim = GetComponent<UnitAnimationDriver>();
            if (anim) anim.PlayDeath();
            Destroy(gameObject, corpseLifetime);
        }
    }
}

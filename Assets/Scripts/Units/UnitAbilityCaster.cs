using System.Collections.Generic;
using InterventionWars.DebugTools;
using UnityEngine;
using UnityEngine.AI;

namespace InterventionWars.Units
{
    /// <summary>
    /// GDD §05 (rama core): habilidades prototipo data-driven. Cada AbilityDefinition se resuelve con un efecto
    /// genérico + log y un destello visual. No son las habilidades finales.
    /// </summary>
    [RequireComponent(typeof(UnitStats))]
    public class UnitAbilityCaster : MonoBehaviour
    {
        [SerializeField] private bool autoCastEnabled = true;
        [SerializeField] private float autoCastCheckInterval = 1f;
        [SerializeField] private float engageRadius = 20f;

        private UnitStats stats;
        private UnitCombat combat;
        private readonly Dictionary<int, float> readyAt = new Dictionary<int, float>();
        private float nextCheck;

        public IReadOnlyList<AbilityDefinition> Abilities =>
            stats && stats.Definition ? stats.Definition.abilities : (IReadOnlyList<AbilityDefinition>)new List<AbilityDefinition>();

        private void Awake()
        {
            stats = GetComponent<UnitStats>();
            combat = GetComponent<UnitCombat>();
        }

        private void Start()
        {
            // Escalonar los primeros usos para que no se disparen todos a la vez.
            var abilities = Abilities;
            for (int i = 0; i < abilities.Count; i++) readyAt[i] = Time.time + Random.Range(2f, 6f);
        }

        public bool IsReady(int index) => !readyAt.TryGetValue(index, out float t) || Time.time >= t;

        /// <summary>Segundos que faltan para poder volver a lanzar la habilidad (HUD §05.4).</summary>
        public float RemainingCooldown(int index)
            => readyAt.TryGetValue(index, out float t) ? Mathf.Max(0f, t - Time.time) : 0f;

        private void Update()
        {
            if (!autoCastEnabled || stats.IsDead || stats.IsStunned || Time.time < nextCheck) return;
            nextCheck = Time.time + autoCastCheckInterval;
            var abilities = Abilities;
            for (int i = 0; i < abilities.Count; i++)
            {
                var a = abilities[i];
                if (!a.autoCast || !IsReady(i)) continue;
                if (TryGetAutoCastPoint(a, out Vector3 point)) { TryCast(i, point); break; }
            }
        }

        private bool TryGetAutoCastPoint(AbilityDefinition a, out Vector3 point)
        {
            point = transform.position;
            UnitStats enemy = combat ? combat.Target : null;
            if (!enemy) enemy = ClosestEnemy(engageRadius);

            switch (a.effect)
            {
                case AbilityEffect.AreaDamage:
                case AbilityEffect.Stun:
                case AbilityEffect.ArmorBreak:
                case AbilityEffect.Leap:
                case AbilityEffect.VisionDebuff:
                    if (!enemy || Vector3.Distance(transform.position, enemy.transform.position) > a.castRange) return false;
                    point = enemy.transform.position;
                    return true;
                case AbilityEffect.AreaHeal:
                    foreach (var u in UnitStats.All)
                        if (u.Faction == stats.Faction && !u.IsDead && u.CurrentHealth < u.MaxHealth * 0.8f &&
                            Vector3.Distance(transform.position, u.transform.position) <= a.radius) return true;
                    return false;
                case AbilityEffect.SelfHeal:
                    return stats.CurrentHealth < stats.MaxHealth * 0.5f;
                case AbilityEffect.Invulnerable:
                case AbilityEffect.SpawnBarrier:
                    if (!enemy) return false;
                    point = transform.position + (enemy.transform.position - transform.position).normalized * 3f;
                    return stats.CurrentHealth < stats.MaxHealth * 0.85f || a.effect == AbilityEffect.SpawnBarrier;
                case AbilityEffect.Reveal:
                    foreach (var u in UnitStats.All)
                        if (stats.IsEnemyOf(u) && u.isHiddenInFog && Vector3.Distance(transform.position, u.transform.position) <= a.radius) return true;
                    return false;
                case AbilityEffect.Utility:
                case AbilityEffect.AreaStealth:
                case AbilityEffect.Lure:
                    return false;
                default:
                    return enemy != null;
            }
        }

        private UnitStats ClosestEnemy(float radius)
        {
            UnitStats best = null; float bestD = radius;
            foreach (var u in UnitStats.All)
            {
                if (!stats.IsEnemyOf(u) || u.IsDead || u.IsEffectivelyHidden) continue;
                float d = Vector3.Distance(transform.position, u.transform.position);
                if (d < bestD) { bestD = d; best = u; }
            }
            return best;
        }

        /// <summary>Lanza la habilidad 'index' sobre 'point'. Usado por auto-cast y por el MapDebugPanel.</summary>
        public bool TryCast(int index, Vector3 point)
        {
            var abilities = Abilities;
            if (index < 0 || index >= abilities.Count || stats.IsDead) return false;
            if (!IsReady(index)) { Debug.Log($"[Ability] {stats.DisplayName}: '{abilities[index].abilityName}' en enfriamiento"); return false; }
            var a = abilities[index];
            readyAt[index] = Time.time + a.cooldown;
            Debug.Log($"[Ability] {stats.DisplayName} usa '{a.abilityName}' ({a.effect}) en {point}", this);
            if (a.delay > 0f) StartCoroutine(Delayed(a, point)); else Resolve(a, point);
            return true;
        }

        private System.Collections.IEnumerator Delayed(AbilityDefinition a, Vector3 point)
        {
            AbilityFx.Flash(point, a.radius, new Color(1f, 0.3f, 0.1f, 0.15f), a.delay);
            yield return new WaitForSeconds(a.delay);
            if (this && !stats.IsDead) Resolve(a, point);
        }

        private void Resolve(AbilityDefinition a, Vector3 point)
        {
            Vector3 self = transform.position;
            switch (a.effect)
            {
                case AbilityEffect.AreaDamage:
                    foreach (var u in InRadius(point, a.radius, enemies: true)) u.TakeDamage(a.magnitude, stats, false);
                    AbilityFx.Flash(point, a.radius, new Color(1f, 0.45f, 0.1f, 0.45f), 0.6f);
                    break;
                case AbilityEffect.AreaHeal:
                    StartCoroutine(HealOverTime(a));
                    AbilityFx.Flash(self, a.radius, new Color(0.2f, 1f, 0.4f, 0.35f), Mathf.Max(0.6f, a.duration));
                    break;
                case AbilityEffect.AreaCombatBuff:
                    foreach (var u in InRadius(self, a.radius, enemies: false))
                    {
                        u.AddModifier(ModifierType.AttackSpeed, a.magnitude, a.duration);
                        u.AddModifier(ModifierType.DamageResist, a.magnitude, a.duration);
                    }
                    AbilityFx.Flash(self, a.radius, new Color(0.3f, 0.7f, 1f, 0.35f), 0.8f);
                    break;
                case AbilityEffect.AreaDamageSpeedBuff:
                    foreach (var u in InRadius(self, a.radius, enemies: false))
                    {
                        u.AddModifier(ModifierType.Damage, a.magnitude, a.duration);
                        u.AddModifier(ModifierType.MoveSpeed, a.magnitude, a.duration);
                    }
                    AbilityFx.Flash(self, a.radius, new Color(0.7f, 0.2f, 1f, 0.35f), 0.8f);
                    break;
                case AbilityEffect.AreaMoveSpeedBuff:
                    foreach (var u in InRadius(self, a.radius, enemies: false)) u.AddModifier(ModifierType.MoveSpeed, a.magnitude, a.duration);
                    AbilityFx.Flash(self, a.radius, new Color(1f, 1f, 0.3f, 0.3f), 0.6f);
                    break;
                case AbilityEffect.AreaShield:
                    foreach (var u in InRadius(self, a.radius, enemies: false)) u.AddShield(a.magnitude);
                    AbilityFx.Flash(self, a.radius, new Color(0.3f, 0.9f, 1f, 0.35f), 0.8f);
                    break;
                case AbilityEffect.AreaStealth:
                    foreach (var u in InRadius(self, a.radius, enemies: false)) u.AddModifier(ModifierType.Stealth, a.magnitude, a.duration);
                    AbilityFx.Flash(self, a.radius, new Color(0.4f, 0.5f, 0.6f, 0.3f), 0.8f);
                    break;
                case AbilityEffect.Reveal:
                    foreach (var u in InRadius(point, a.radius, enemies: true)) u.Reveal(a.duration);
                    AbilityFx.Flash(point, a.radius, new Color(1f, 1f, 1f, 0.25f), 0.8f);
                    break;
                case AbilityEffect.Stun:
                    foreach (var u in InRadius(point, a.radius, enemies: true)) { u.Stun(a.duration); if (a.magnitude > 0) u.TakeDamage(a.magnitude, stats, false); }
                    AbilityFx.Flash(point, a.radius, new Color(0.4f, 0.6f, 1f, 0.45f), 0.6f);
                    break;
                case AbilityEffect.VisionDebuff:
                    foreach (var u in InRadius(point, a.radius, enemies: true)) u.AddModifier(ModifierType.Vision, -a.magnitude, a.duration);
                    AbilityFx.Flash(point, a.radius, new Color(0.5f, 0.5f, 0.5f, 0.4f), 1f);
                    break;
                case AbilityEffect.ArmorBreak:
                    foreach (var u in InRadius(point, a.radius, enemies: true)) u.AddModifier(ModifierType.ArmorBreak, a.magnitude, a.duration);
                    AbilityFx.Flash(point, a.radius, new Color(1f, 0.2f, 0.6f, 0.4f), 0.6f);
                    break;
                case AbilityEffect.SpawnBarrier:
                    SpawnBarrier(point, a);
                    break;
                case AbilityEffect.Leap:
                    var agent = GetComponent<NavMeshAgent>();
                    if (NavMesh.SamplePosition(point, out var hit, 4f, NavMesh.AllAreas))
                    {
                        if (agent && agent.isOnNavMesh) agent.Warp(hit.position); else transform.position = hit.position;
                    }
                    foreach (var u in InRadius(transform.position, a.radius, enemies: true)) { u.TakeDamage(a.magnitude, stats, false); u.Stun(a.duration); }
                    AbilityFx.Flash(transform.position, a.radius, new Color(0.6f, 0.1f, 1f, 0.5f), 0.6f);
                    break;
                case AbilityEffect.SelfHeal:
                    stats.Heal(a.magnitude);
                    AbilityFx.Flash(self, 2f, new Color(0.2f, 1f, 0.6f, 0.4f), 0.6f);
                    break;
                case AbilityEffect.Invulnerable:
                    stats.SetInvulnerable(a.duration);
                    AbilityFx.Flash(self, 2.5f, new Color(0.7f, 0.4f, 1f, 0.4f), a.duration);
                    break;
                case AbilityEffect.Lure:
                    foreach (var u in InRadius(self, a.radius, enemies: true))
                        if (u.TryGetComponent(out EnemyPatrol patrol)) patrol.Investigate(self);
                    AbilityFx.Flash(self, a.radius, new Color(1f, 0.9f, 0.2f, 0.3f), 0.8f);
                    break;
                default:
                    AbilityFx.Flash(self, 2f, new Color(1f, 1f, 1f, 0.3f), 0.5f);
                    Debug.Log($"[Ability] '{a.abilityName}' es un prototipo utilitario: {a.description}", this);
                    break;
            }
        }

        private System.Collections.IEnumerator HealOverTime(AbilityDefinition a)
        {
            float end = Time.time + Mathf.Max(0.1f, a.duration);
            while (Time.time < end && this && !stats.IsDead)
            {
                foreach (var u in InRadius(transform.position, a.radius, enemies: false)) u.Heal(a.magnitude * Time.deltaTime);
                yield return null;
            }
        }

        private void SpawnBarrier(Vector3 point, AbilityDefinition a)
        {
            var wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
            wall.name = $"Barrier_{a.abilityName}";
            Vector3 fwd = (point - transform.position); fwd.y = 0f;
            wall.transform.position = point + Vector3.up * 1.2f;
            wall.transform.rotation = fwd.sqrMagnitude > 0.01f ? Quaternion.LookRotation(fwd) : transform.rotation;
            wall.transform.localScale = new Vector3(a.radius, 2.4f, 0.4f);
            wall.GetComponent<Renderer>().sharedMaterial = DebugVisuals.CreateTransparentMaterial(new Color(0.3f, 0.8f, 1f, 0.45f));
            var obstacle = wall.AddComponent<NavMeshObstacle>();
            obstacle.carving = true;
            Destroy(wall, Mathf.Max(1f, a.duration));
        }

        private List<UnitStats> InRadius(Vector3 center, float radius, bool enemies)
        {
            var list = new List<UnitStats>();
            foreach (var u in UnitStats.All)
            {
                if (u.IsDead) continue;
                bool isEnemy = stats.IsEnemyOf(u);
                if (enemies != isEnemy) continue;
                if (Vector3.Distance(center, u.transform.position) <= radius) list.Add(u);
            }
            return list;
        }
    }

    public static class AbilityFx
    {
        public static void Flash(Vector3 position, float radius, Color color, float duration)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            go.name = "AbilityFx";
            Object.Destroy(go.GetComponent<Collider>());
            go.transform.position = position + Vector3.up * 0.1f;
            go.transform.localScale = new Vector3(radius * 2f, 0.05f, radius * 2f);
            go.GetComponent<Renderer>().sharedMaterial = DebugVisuals.CreateTransparentMaterial(color);
            Object.Destroy(go, Mathf.Max(0.1f, duration));
        }
    }
}

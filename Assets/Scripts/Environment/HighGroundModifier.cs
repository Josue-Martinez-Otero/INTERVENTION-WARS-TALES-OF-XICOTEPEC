using UnityEngine;

namespace InterventionWars.Environment
{
    /// <summary>
    /// GDD §04: si el atacante está por encima del objetivo más allá del umbral,
    /// obtiene +25% de rango y +20% de probabilidad/daño crítico.
    /// </summary>
    public class HighGroundModifier : MonoBehaviour
    {
        [SerializeField] private float heightThreshold = 3.5f;
        [SerializeField, Range(0f, 1f)] private float rangeBonus = 0.25f;
        [SerializeField, Range(0f, 1f)] private float critChanceBonus = 0.2f;
        [SerializeField, Range(0f, 1f)] private float critDamageBonus = 0.2f;
        [SerializeField] private bool logBonus = true;
        [SerializeField] private float logInterval = 3f;

        private float nextLog;

        public bool HasHighGround(float attackerY, float targetY) => attackerY - targetY >= heightThreshold;
        public float GetRangeMultiplier(float attackerY, float targetY) => HasHighGround(attackerY, targetY) ? 1f + rangeBonus : 1f;
        public float GetCritChanceBonus(float attackerY, float targetY) => HasHighGround(attackerY, targetY) ? critChanceBonus : 0f;
        public float GetCritDamageMultiplier(float attackerY, float targetY) => HasHighGround(attackerY, targetY) ? 1f + critDamageBonus : 1f;

        public void ReportBonus(string attacker, string target, float heightDiff)
        {
            if (!logBonus || Time.time < nextLog) return;
            nextLog = Time.time + logInterval;
            Debug.Log($"[HighGround] {attacker} tiene ventaja de altura sobre {target} (+{heightDiff:F1} m): +{rangeBonus * 100:F0}% rango, +{critChanceBonus * 100:F0}% crítico", this);
        }
    }
}

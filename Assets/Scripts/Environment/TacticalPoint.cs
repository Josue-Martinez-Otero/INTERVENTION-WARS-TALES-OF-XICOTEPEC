using System.Collections.Generic;
using UnityEngine;

namespace InterventionWars.Environment
{
    public enum TacticalPointCategory { AlliedBase, Objective, Boss, Spawn }

    /// <summary>Punto táctico con nombre usado por el MapDebugPanel para teletransporte.</summary>
    public class TacticalPoint : MonoBehaviour
    {
        public static readonly List<TacticalPoint> All = new List<TacticalPoint>();

        [SerializeField] private string label = "Punto Táctico";
        [SerializeField] private TacticalPointCategory category = TacticalPointCategory.Objective;

        public string Label => string.IsNullOrEmpty(label) ? name : label;
        public TacticalPointCategory Category => category;

        private void OnEnable() { if (!All.Contains(this)) All.Add(this); }
        private void OnDisable() => All.Remove(this);

        private void OnDrawGizmos()
        {
            Gizmos.color = category == TacticalPointCategory.AlliedBase ? Color.cyan :
                           category == TacticalPointCategory.Boss ? Color.magenta : Color.yellow;
            Gizmos.DrawWireSphere(transform.position, 2f);
            Gizmos.DrawLine(transform.position, transform.position + Vector3.up * 6f);
        }
    }
}

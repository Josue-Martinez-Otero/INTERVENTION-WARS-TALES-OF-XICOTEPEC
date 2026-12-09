using System;
using System.Collections.Generic;
using InterventionWars.Units;
using UnityEngine;

namespace InterventionWars.Objectives
{
    /// <summary>
    /// GDD §04.1 (Nivel 1): Inhibidor de Plasma hackeable. Con un ingeniero/héroe de La Coalición
    /// dentro del radio, la barra sube de 0 a 100 % en 15 s (9 s si hackea el Dron Chispas o Mateo).
    /// Si una patrulla Ascendida entra al radio de combate o el hacker recibe daño, el progreso
    /// se reinicia a 0 y se emite la alerta "¡HACKEO INTERRUMPIDO!".
    /// </summary>
    public class InhibitorCaptureNode : MonoBehaviour
    {
        public static readonly List<InhibitorCaptureNode> All = new List<InhibitorCaptureNode>();

        [Header("Identidad")]
        [SerializeField] private string inhibitorName = "Inhibidor de Plasma";

        [Header("Hackeo")]
        [SerializeField] private float hackRadius = 12f;
        [SerializeField] private float hackDuration = 15f;
        [SerializeField] private float acceleratedDuration = 9f;
        [SerializeField] private float combatRadius = 22f;
        [SerializeField] private string[] fastHackerNames = { "Chispas", "Mateo" };

        [Header("Diagnóstico")]
        [SerializeField] private bool logEvents = true;

        public string InhibitorName => inhibitorName;
        public float Progress { get; private set; }
        public bool IsCaptured { get; private set; }
        public bool IsBeingHacked => hacker != null && !IsCaptured;
        public float HackRadius => hackRadius;
        public UnitStats Hacker => hacker;

        /// <summary>0..1 para la barra de dominación del HUD.</summary>
        public event Action<InhibitorCaptureNode> ProgressChanged;
        public event Action<InhibitorCaptureNode> Captured;
        public event Action<InhibitorCaptureNode, string> Interrupted;

        public static int CapturedCount
        {
            get
            {
                int n = 0;
                foreach (var i in All) if (i && i.IsCaptured) n++;
                return n;
            }
        }

        private UnitStats hacker;
        private float lastHackerHealth;
        private float nextInterruptLog;

        private void OnEnable() { if (!All.Contains(this)) All.Add(this); }
        private void OnDisable() { All.Remove(this); }

        private void Start()
        {
            if (logEvents)
                Debug.Log($"[Inhibitor] '{inhibitorName}' activo en {transform.position} (hackeo {hackDuration:F0} s / {acceleratedDuration:F0} s acelerado)");
        }

        private void Update()
        {
            if (IsCaptured) return;

            hacker = FindHacker();
            if (!hacker)
            {
                hacker = null;
                return;
            }

            if (IsUnderAttack()) return;

            float duration = IsFastHacker(hacker) ? acceleratedDuration : hackDuration;
            Progress = Mathf.Clamp01(Progress + Time.deltaTime / Mathf.Max(1f, duration));
            lastHackerHealth = hacker.CurrentHealth;
            ProgressChanged?.Invoke(this);

            if (Progress >= 1f) Capture();
        }

        private UnitStats FindHacker()
        {
            UnitStats best = null;
            float bestSqr = hackRadius * hackRadius;
            foreach (var u in UnitStats.All)
            {
                if (!u || u.IsDead || u.Faction != Faction.Coalition) continue;
                float d = (u.transform.position - transform.position).sqrMagnitude;
                if (d > bestSqr) continue;
                bool fast = IsFastHacker(u);
                if (!best) { best = u; bestSqr = d; }
                else if (fast && !IsFastHacker(best)) best = u;
            }
            return best;
        }

        private bool IsFastHacker(UnitStats u)
        {
            if (!u) return false;
            string n = u.DisplayName ?? string.Empty;
            foreach (var candidate in fastHackerNames)
                if (!string.IsNullOrEmpty(candidate) && n.IndexOf(candidate, StringComparison.OrdinalIgnoreCase) >= 0) return true;
            return false;
        }

        private bool IsUnderAttack()
        {
            // 1) patrulla enemiga dentro del radio de combate
            float sqr = combatRadius * combatRadius;
            foreach (var u in UnitStats.All)
            {
                if (!u || u.IsDead || u.Faction != Faction.Ascended) continue;
                if ((u.transform.position - transform.position).sqrMagnitude <= sqr)
                {
                    Interrupt($"patrulla {u.DisplayName} en el perímetro");
                    return true;
                }
            }

            // 2) el hacker recibió daño desde el último frame
            if (hacker && hacker.CurrentHealth < lastHackerHealth - 0.01f)
            {
                Interrupt("el ingeniero está bajo fuego");
                return true;
            }
            return false;
        }

        private void Interrupt(string reason)
        {
            bool hadProgress = Progress > 0.01f;
            Progress = 0f;
            hacker = null;
            ProgressChanged?.Invoke(this);
            if (!hadProgress) return;
            if (logEvents && Time.time >= nextInterruptLog)
            {
                nextInterruptLog = Time.time + 1f;
                Debug.Log($"[Inhibitor] ¡HACKEO INTERRUMPIDO! '{inhibitorName}': {reason}");
            }
            Interrupted?.Invoke(this, reason);
        }

        private void Capture()
        {
            IsCaptured = true;
            Progress = 1f;
            ProgressChanged?.Invoke(this);
            if (logEvents)
                Debug.Log($"[Inhibitor] '{inhibitorName}' CAPTURADO ({CapturedCount}/{Mathf.Max(1, All.Count)} inhibidores)");
            Captured?.Invoke(this);
        }

        /// <summary>GDD §06: el panel de debug completa el hackeo al instante.</summary>
        public void DebugForceComplete()
        {
            if (IsCaptured) return;
            Progress = 0.99f;
            Capture();
        }

        private void OnDrawGizmosSelected()
        {
            Gizmos.color = new Color(0.3f, 0.9f, 1f, 0.8f);
            Gizmos.DrawWireSphere(transform.position, hackRadius);
            Gizmos.color = new Color(1f, 0.4f, 0.3f, 0.5f);
            Gizmos.DrawWireSphere(transform.position, combatRadius);
        }
    }
}

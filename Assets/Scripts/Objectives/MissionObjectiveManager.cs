using System;
using InterventionWars.Economy;
using InterventionWars.Units;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace InterventionWars.Objectives
{
    public enum ObjectiveMode { Inhibitors, Purification, GravitonShield, Generic }

    /// <summary>
    /// GDD §05: estado de misión del nivel. Traduce los eventos de los objetivos concretos
    /// (inhibidores del N1, purificación del N2, cúpula del N3) a una línea de seguimiento
    /// para el HUD y decide cuándo la misión está cumplida.
    /// </summary>
    public class MissionObjectiveManager : MonoBehaviour
    {
        public static MissionObjectiveManager Instance { get; private set; }

        [Header("Configuración")]
        [SerializeField] private ObjectiveMode mode = ObjectiveMode.Generic;
        [SerializeField] private string missionTitle = "Operación táctica";
        [Tooltip("Inhibidores necesarios (N1).")]
        [SerializeField] private int inhibitorsRequired = 3;
        [Tooltip("Niveles tecnológicos totales necesarios (N2).")]
        [SerializeField] private int purifierLevelsRequired = 2;
        [SerializeField] private bool autoDetectModeByScene = true;
        [SerializeField] private bool logEvents = true;

        public ObjectiveMode Mode => mode;
        public string MissionTitle => missionTitle;
        public bool IsComplete { get; private set; }
        public string LastAlert { get; private set; }

        /// <summary>Texto dinámico para la barra superior (p. ej. "Inhibidores Desactivados: 1/3").</summary>
        public string Summary
        {
            get
            {
                switch (mode)
                {
                    case ObjectiveMode.Inhibitors:
                        return $"Inhibidores Desactivados: {InhibitorCaptureNode.CapturedCount}/{Mathf.Max(1, inhibitorsRequired)}";
                    case ObjectiveMode.Purification:
                    {
                        var p = FindAnyObjectByType<WaterPurifierMinigame>();
                        int lv = p ? p.TotalLevels : 0;
                        int req = Mathf.Max(1, purifierLevelsRequired);
                        // Los niveles reales pueden superar la meta (3 ramas x 3 niveles = 9):
                        // la barra nunca debe mostrar 3/2, se limita al objetivo.
                        return $"Ramas de filtrado: {Mathf.Min(lv, req)}/{req}";
                    }
                    case ObjectiveMode.GravitonShield:
                    {
                        var g = FindAnyObjectByType<GravitonShieldController>();
                        return g ? $"Integridad del Escudo: {g.Integrity:P0} ({g.DestroyedGenerators}/{g.TotalGenerators} generadores)" : "Escudo: —";
                    }
                    default:
                        return IsComplete ? "Objetivo cumplido" : "Objetivo en curso";
                }
            }
        }

        public event Action Changed;
        public event Action<string> AlertRaised;
        public event Action Victory;

        private WaterPurifierMinigame purifier;
        private GravitonShieldController graviton;

        private void Awake()
        {
            if (Instance && Instance != this) { Destroy(gameObject); return; }
            Instance = this;
            if (autoDetectModeByScene) DetectMode();
        }

        private void OnDestroy() { if (Instance == this) Instance = null; }

        private void DetectMode()
        {
            string scene = SceneManager.GetActiveScene().name;
            if (scene.Contains("Level1")) { mode = ObjectiveMode.Inhibitors; missionTitle = "Emboscada en el Bosque de Niebla"; }
            else if (scene.Contains("Level2")) { mode = ObjectiveMode.Purification; missionTitle = "Represa Necaxa"; }
            else if (scene.Contains("Level3")) { mode = ObjectiveMode.GravitonShield; missionTitle = "Cerro de la Ceiba"; }
            else if (InhibitorCaptureNode.All.Count > 0) mode = ObjectiveMode.Inhibitors;
        }

        private void Start()
        {
            purifier = FindAnyObjectByType<WaterPurifierMinigame>();
            graviton = FindAnyObjectByType<GravitonShieldController>();

            foreach (var node in InhibitorCaptureNode.All)
            {
                node.Captured += OnInhibitorCaptured;
                node.Interrupted += OnInhibitorInterrupted;
            }
            if (graviton) graviton.Collapsed += OnShieldCollapsed;
            if (purifier) purifier.Changed += Evaluate;

            if (logEvents)
                Debug.Log($"[Mission] '{missionTitle}' modo={mode} objetivo='{Summary}'");
            Evaluate();
        }

        private void OnDestroy_Unsubscribe()
        {
            foreach (var node in InhibitorCaptureNode.All)
            {
                if (!node) continue;
                node.Captured -= OnInhibitorCaptured;
                node.Interrupted -= OnInhibitorInterrupted;
            }
            if (graviton) graviton.Collapsed -= OnShieldCollapsed;
            if (purifier) purifier.Changed -= Evaluate;
        }

        private void OnDisable() => OnDestroy_Unsubscribe();

        private void OnInhibitorCaptured(InhibitorCaptureNode node) => Evaluate();

        private void OnInhibitorInterrupted(InhibitorCaptureNode node, string reason)
        {
            LastAlert = $"¡HACKEO INTERRUMPIDO! {node.InhibitorName}: {reason}";
            AlertRaised?.Invoke(LastAlert);
            Changed?.Invoke();
        }

        private void OnShieldCollapsed(GravitonShieldController shield) => Evaluate();

        private void Evaluate()
        {
            if (IsComplete) return;
            bool complete = false;
            switch (mode)
            {
                case ObjectiveMode.Inhibitors:
                    complete = InhibitorCaptureNode.CapturedCount >= Mathf.Max(1, inhibitorsRequired);
                    break;
                case ObjectiveMode.Purification:
                    complete = purifier && purifier.TotalLevels >= Mathf.Max(1, purifierLevelsRequired);
                    break;
                case ObjectiveMode.GravitonShield:
                    complete = graviton && graviton.IsCollapsed;
                    break;
            }
            Changed?.Invoke();
            if (!complete) return;
            IsComplete = true;
            if (logEvents) Debug.Log($"[Mission] OBJETIVO CUMPLIDO: {missionTitle}");
            Victory?.Invoke();
        }

        /// <summary>GDD §06: simula el cumplimiento del objetivo del nivel actual.</summary>
        public void DebugCompleteObjective()
        {
            switch (mode)
            {
                case ObjectiveMode.Inhibitors:
                    foreach (var node in InhibitorCaptureNode.All) if (node && !node.IsCaptured) { node.DebugForceComplete(); break; }
                    break;
                case ObjectiveMode.Purification:
                    if (purifier)
                    {
                        purifier.DebugFill(3);
                        purifier.Purify(TechBranch.Armor);
                        purifier.Purify(TechBranch.Ammo);
                    }
                    break;
                case ObjectiveMode.GravitonShield:
                    if (graviton) while (!graviton.IsCollapsed) if (!graviton.DestroyNextGenerator()) break;
                    break;
                default:
                    Evaluate();
                    break;
            }
            Evaluate();
        }
    }
}

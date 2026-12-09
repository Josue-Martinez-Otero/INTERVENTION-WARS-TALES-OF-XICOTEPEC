using System.Collections.Generic;
using InterventionWars.Building;
using InterventionWars.Economy;
using InterventionWars.Objectives;
using InterventionWars.Units;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace InterventionWars.UI
{
    /// <summary>
    /// GDD §05: HUD táctico multiplataforma. Construye un Canvas 1920×1080 (CanvasScaler
    /// Scale With Screen Size) con las cuatro zonas del GDD: barra superior de recursos y
    /// objetivos, minimapa inferior izquierdo, inspección inferior central y cuadrícula de
    /// acciones/construcción inferior derecha. Gestiona también la selección por clic.
    /// </summary>
    public class RTSHudManager : MonoBehaviour
    {
        public static RTSHudManager Instance { get; private set; }

        [Header("Comportamiento")]
        [SerializeField] private Key toggleHudKey = Key.H;
        [SerializeField] private bool logEvents = true;
        [SerializeField] private float alertDuration = 4f;
        [Tooltip("Sólo se activa en escenas con ejército propio: evita derrotas falsas al inicio.")]
        [SerializeField] private bool enableDefeatCheck;

        public SelectionPanelUI Selection { get; private set; }
        public AbilityBarUI Abilities { get; private set; }
        public BuildMenuUI BuildMenu { get; private set; }
        public MinimapController Minimap { get; private set; }
        public PurificationModalUI PurificationModal { get; private set; }
        public VictoryDefeatModalUI EndModal { get; private set; }
        public Canvas Canvas { get; private set; }

        private Text suppliesText, energyText, populationText, objectiveText, titleText, alertText;
        private Image alertBg, suppliesIcon, energyIcon;
        private RectTransform abilityPanel, buildPanel;
        private Button purifyButton;
        private float alertUntil, nextObjectiveRefresh, nextDefeatCheck;
        private float suppliesFlashUntil, energyFlashUntil;

        private readonly List<UnitStats> squad = new List<UnitStats>();
        private MissionObjectiveManager mission;
        private WaterPurifierMinigame purifier;

        private void Awake()
        {
            if (Instance && Instance != this) { Destroy(gameObject); return; }
            Instance = this;
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
            Unsubscribe();
        }

        private void Start()
        {
            EnsureEventSystem();
            BuildUI();
            Subscribe();
            RefreshResources();
            RefreshObjective();
            if (logEvents) Debug.Log("[HUD] HUD táctico construido (1920×1080, 4 zonas del GDD §05)");
        }

        private void OnDisable() => Unsubscribe();

        private static void EnsureEventSystem()
        {
            if (FindAnyObjectByType<EventSystem>()) return;
            var es = new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
            DontDestroyOnLoad(es);
        }

        // ------------------------------------------------------------------ BUILD
        private void BuildUI()
        {
            Canvas = GetComponent<Canvas>();
            if (Canvas)
            {
                // El prefab HUD_Canvas ya trae Canvas: se reutiliza en lugar de anidar otro.
                Canvas.renderMode = RenderMode.ScreenSpaceOverlay;
                if (Canvas.sortingOrder == 0) Canvas.sortingOrder = 100;
                var existingScaler = Canvas.GetComponent<CanvasScaler>();
                if (!existingScaler) existingScaler = Canvas.gameObject.AddComponent<CanvasScaler>();
                existingScaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
                existingScaler.referenceResolution = new Vector2(1920f, 1080f);
                existingScaler.matchWidthOrHeight = 0.5f;
                if (!Canvas.GetComponent<GraphicRaycaster>()) Canvas.gameObject.AddComponent<GraphicRaycaster>();
            }
            else
            {
                var canvasGO = new GameObject("HUD_Canvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
                canvasGO.transform.SetParent(transform, false);
                Canvas = canvasGO.GetComponent<Canvas>();
                Canvas.renderMode = RenderMode.ScreenSpaceOverlay;
                Canvas.sortingOrder = 100;
                var scaler = canvasGO.GetComponent<CanvasScaler>();
                scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
                scaler.referenceResolution = new Vector2(1920f, 1080f);
                scaler.matchWidthOrHeight = 0.5f;
            }

            var root = Canvas.transform;

            // 1) Barra superior
            var topBar = UiKit.Stretch(root, "TopBar", 0f, 0f, 0f, 0f, UiKit.PanelColor);
            topBar.anchorMin = new Vector2(0f, 1f);
            topBar.anchorMax = new Vector2(1f, 1f);
            topBar.pivot = new Vector2(0.5f, 1f);
            topBar.offsetMin = new Vector2(0f, -66f);
            topBar.offsetMax = Vector2.zero;

            var suppliesRT = UiKit.Anchor(topBar, "Supplies", new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(18f, 10f), new Vector2(230f, 24f));
            suppliesIcon = UiKit.Anchor(topBar, "SuppliesIcon", new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(18f, 12f), new Vector2(6f, 28f), UiKit.SuppliedColor).GetComponent<Image>();
            suppliesRT.offsetMin = new Vector2(30f, -12f);
            suppliesText = UiKit.Label(suppliesRT, "SUMINISTROS 0", 17, UiKit.SuppliedColor, TextAnchor.MiddleLeft, FontStyle.Bold);

            var energyRT = UiKit.Anchor(topBar, "Energy", new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(250f, 10f), new Vector2(230f, 24f));
            energyIcon = UiKit.Anchor(topBar, "EnergyIcon", new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(250f, 12f), new Vector2(6f, 28f), UiKit.EnergyColor).GetComponent<Image>();
            energyRT.offsetMin = new Vector2(262f, -12f);
            energyText = UiKit.Label(energyRT, "ENERGÍA 0", 17, UiKit.EnergyColor, TextAnchor.MiddleLeft, FontStyle.Bold);

            var popRT = UiKit.Anchor(topBar, "Population", new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(470f, 10f), new Vector2(180f, 24f));
            populationText = UiKit.Label(popRT, "POBLACIÓN 0/60", 15, UiKit.TextColor, TextAnchor.MiddleLeft);

            var titleRT = UiKit.Anchor(topBar, "Title", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, 12f), new Vector2(700f, 24f));
            titleText = UiKit.Label(titleRT, "INTERVENTION WARS", 18, UiKit.AccentColor, TextAnchor.MiddleCenter, FontStyle.Bold);
            var objRT = UiKit.Anchor(topBar, "Objective", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, -12f), new Vector2(760f, 22f));
            objectiveText = UiKit.Label(objRT, "—", 14, UiKit.TextColor, TextAnchor.MiddleCenter);

            purifyButton = UiKit.Button(topBar, "PURIFICAR", new Color(0.2f, 0.35f, 0.5f, 0.95f), 14, out Text purifyLabel);
            var purifyRT = purifyButton.GetComponent<RectTransform>();
            purifyRT.anchorMin = purifyRT.anchorMax = new Vector2(1f, 0.5f);
            purifyRT.pivot = new Vector2(1f, 0.5f);
            purifyRT.anchoredPosition = new Vector2(-16f, 0f);
            purifyRT.sizeDelta = new Vector2(150f, 36f);
            purifyButton.onClick.AddListener(OpenPurificationModal);

            // Banda de alerta
            alertBg = UiKit.Anchor(root, "Alert", new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -78f), new Vector2(880f, 44f), new Color(0.55f, 0.08f, 0.08f, 0.92f)).GetComponent<Image>();
            alertText = UiKit.Label(alertBg.rectTransform, "ALERTA", 18, Color.white, TextAnchor.MiddleCenter, FontStyle.Bold);
            alertBg.gameObject.SetActive(false);

            // 2) Minimapa (inferior izquierdo)
            var minimapRT = UiKit.Anchor(root, "MinimapPanel", new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(16f, 16f), new Vector2(260f, 260f), new Color(0.03f, 0.05f, 0.08f, 0.95f));
            // Sin color: el frame no debe llevar Image, porque MinimapController le añade un RawImage
            // y un GameObject sólo admite un Graphic (si no, AddComponent<RawImage> devuelve null).
            var minimapFrame = UiKit.Stretch(minimapRT, "MinimapImage", 6f, 6f, 26f, 6f);
            Minimap = minimapRT.gameObject.AddComponent<MinimapController>();
            Minimap.Build(minimapFrame);
            var minimapLabelRT = UiKit.Anchor(minimapRT, "Caption", new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(8f, 4f), new Vector2(240f, 18f));
            UiKit.Label(minimapLabelRT, "MAPA TÁCTICO", 12, UiKit.AccentColor, TextAnchor.MiddleLeft, FontStyle.Bold);

            // 3) Inspección (inferior central)
            var selectionRT = UiKit.Anchor(root, "SelectionPanel", new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 16f), new Vector2(560f, 116f), UiKit.PanelColor);
            Selection = selectionRT.gameObject.AddComponent<SelectionPanelUI>();
            Selection.Build(selectionRT);

            // 4) Acciones (inferior derecho)
            buildPanel = UiKit.Anchor(root, "BuildMenuPanel", new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-16f, 326f), new Vector2(320f, 240f), UiKit.PanelColor);
            BuildMenu = buildPanel.gameObject.AddComponent<BuildMenuUI>();
            BuildMenu.Build(buildPanel);

            abilityPanel = UiKit.Anchor(root, "AbilityPanel", new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-16f, 16f), new Vector2(320f, 300f), UiKit.PanelColor);
            Abilities = abilityPanel.gameObject.AddComponent<AbilityBarUI>();
            Abilities.Build(abilityPanel);

            // Modales
            PurificationModal = PurificationModalUI.Create(root);
            EndModal = VictoryDefeatModalUI.Create(root);
        }

        // -------------------------------------------------------------- SUBSCRIBE
        private void Subscribe()
        {
            mission = FindAnyObjectByType<MissionObjectiveManager>();
            purifier = FindAnyObjectByType<WaterPurifierMinigame>();
            if (purifyButton) purifyButton.gameObject.SetActive(purifier != null);

            if (ResourceManager.Instance) ResourceManager.Instance.Changed += RefreshResources;
            if (ResourceManager.Instance) ResourceManager.Instance.InsufficientFunds += OnInsufficientFunds;
            if (mission)
            {
                mission.Changed += RefreshObjective;
                mission.AlertRaised += ShowAlert;
                mission.Victory += OnVictory;
                if (titleText) titleText.text = mission.MissionTitle.ToUpperInvariant();
            }
        }

        private void Unsubscribe()
        {
            if (ResourceManager.Instance)
            {
                ResourceManager.Instance.Changed -= RefreshResources;
                ResourceManager.Instance.InsufficientFunds -= OnInsufficientFunds;
            }
            if (mission)
            {
                mission.Changed -= RefreshObjective;
                mission.AlertRaised -= ShowAlert;
                mission.Victory -= OnVictory;
            }
        }

        // ---------------------------------------------------------------- REFRESH
        public void RefreshResources()
        {
            var rm = ResourceManager.Instance;
            if (!rm) return;
            suppliesText.text = $"SUMINISTROS {rm.Supplies:F0}";
            energyText.text = $"ENERGÍA {rm.Energy:F0}";
            populationText.text = $"POBLACIÓN {rm.PopulationUsed}/{rm.PopulationCap}";
            suppliesText.color = Time.time < suppliesFlashUntil ? UiKit.DangerColor : UiKit.SuppliedColor;
            energyText.color = Time.time < energyFlashUntil ? UiKit.DangerColor : UiKit.EnergyColor;
        }

        private void OnInsufficientFunds(ResourceType type)
        {
            if (type == ResourceType.Supplies) suppliesFlashUntil = Time.time + 0.8f;
            else energyFlashUntil = Time.time + 0.8f;
            ShowAlert($"RECURSOS INSUFICIENTES: {(type == ResourceType.Supplies ? "Suministros" : "Energía")}");
        }

        private void RefreshObjective()
        {
            if (!objectiveText) return;
            mission = mission ? mission : FindAnyObjectByType<MissionObjectiveManager>();
            objectiveText.text = mission ? mission.Summary : "—";
            if (titleText && mission) titleText.text = mission.MissionTitle.ToUpperInvariant();
        }

        public void ShowAlert(string message)
        {
            if (!alertText) return;
            alertText.text = message;
            alertBg.gameObject.SetActive(true);
            alertUntil = Time.time + alertDuration;
            Debug.Log($"[HUD] ALERTA: {message}");
        }

        public void OpenPurificationModal()
        {
            purifier = purifier ? purifier : FindAnyObjectByType<WaterPurifierMinigame>();
            if (!purifier) { ShowAlert("Esta misión no tiene estación de purificación"); return; }
            if (!PurificationModal) PurificationModal = PurificationModalUI.Create(Canvas.transform);
            PurificationModal.Open(purifier);
        }

        private void OnVictory()
        {
            if (!EndModal) EndModal = VictoryDefeatModalUI.Create(Canvas.transform);
            var rm = ResourceManager.Instance;
            string stats = rm ? $"Suministros finales: {rm.Supplies:F0}\nEnergía final: {rm.Energy:F0}\nPoblación: {rm.PopulationUsed}/{rm.PopulationCap}" : string.Empty;
            EndModal.Show(true, "VICTORIA", mission ? mission.MissionTitle : "Misión cumplida", stats, "CONTINUAR", () =>
            {
                Debug.Log("[HUD] Victoria confirmada por el jugador");
            });
        }

        private void ShowDefeat()
        {
            if (!EndModal) EndModal = VictoryDefeatModalUI.Create(Canvas.transform);
            EndModal.Show(false, "DERROTA", "El destacamento fue aniquilado", "Reinicia el nivel desde el panel de debug (F1)", "REINTENTAR", () =>
            {
                SceneManager.LoadScene(SceneManager.GetActiveScene().name);
            });
        }

        // ----------------------------------------------------------------- UPDATE
        private void Update()
        {
            var kb = Keyboard.current;
            if (kb != null && kb[toggleHudKey].wasPressedThisFrame)
            {
                Canvas.enabled = !Canvas.enabled;
                Debug.Log($"[HUD] HUD {(Canvas.enabled ? "visible" : "oculta")}");
            }

            if (alertBg && alertBg.gameObject.activeSelf && Time.time >= alertUntil) alertBg.gameObject.SetActive(false);

            if (Time.time >= nextObjectiveRefresh)
            {
                nextObjectiveRefresh = Time.time + 0.35f;
                RefreshObjective();
            }

            HandleSelectionInput();

            if (Time.time >= nextDefeatCheck)
            {
                nextDefeatCheck = Time.time + 1f;
                foreach (var u in UnitStats.All)
                    if (u && !u.IsDead && u.Faction == Faction.Coalition) { hadArmy = true; break; }
                CheckDefeat();
            }
        }

        private void CheckDefeat()
        {
            if (!enableDefeatCheck) return;
            if (mission && mission.IsComplete) return;
            if (EndModal && EndModal.IsOpen) return;

            bool anyCoalition = false;
            foreach (var u in UnitStats.All)
            {
                if (!u || u.IsDead || u.Faction != Faction.Coalition) continue;
                anyCoalition = true;
                break;
            }
            if (anyCoalition || !hadArmy) return;
            ShowDefeat();
        }

        private bool hadArmy;

        private void HandleSelectionInput()
        {
            var kb = Keyboard.current;
            if (kb != null && kb.escapeKey.wasPressedThisFrame) SelectNothing();

            if (kb != null && kb.bKey.wasPressedThisFrame && BuildMenu) BuildMenu.Toggle();

            var mouse = Mouse.current;
            if (mouse == null || !mouse.leftButton.wasPressedThisFrame) return;
            if (EventSystem.current && EventSystem.current.IsPointerOverGameObject()) return;
            if (BuildingSystem.Instance && BuildingSystem.Instance.IsPlacing) return;

            var cam = Camera.main;
            if (!cam) return;
            Ray ray = cam.ScreenPointToRay(mouse.position.ReadValue());
            if (!Physics.Raycast(ray, out RaycastHit hit, 4000f)) { SelectNothing(); return; }

            var structure = hit.collider.GetComponentInParent<BuildableStructure>();
            var unit = hit.collider.GetComponentInParent<UnitStats>();

            if (unit && !unit.IsDead)
            {
                bool additive = kb != null && kb.leftShiftKey.isPressed;
                SelectUnit(unit, additive);
                return;
            }
            if (structure) { SelectStructure(structure); return; }
            SelectNothing();
        }

        public void SelectUnit(UnitStats unit, bool additive = false)
        {
            if (!unit) return;
            if (!additive) squad.Clear();
            if (!squad.Contains(unit)) squad.Add(unit);

            Selection.ShowSquad(squad);

            UnitStats hero = null;
            foreach (var u in squad)
                if (u && u.GetComponent<UnitAbilityCaster>()) { hero = u; break; }

            if (hero)
            {
                Abilities.BindHero(hero);
                BuildMenu.SetVisible(false);
                abilityPanel.gameObject.SetActive(true);
            }
            else
            {
                Abilities.Clear();
                abilityPanel.gameObject.SetActive(false);
                BuildMenu.SetVisible(true);
            }

            Debug.Log($"[HUD] Selección: {(hero ? hero.DisplayName : unit.DisplayName)} (escuadrón {squad.Count})");
        }

        public void SelectStructure(BuildableStructure structure)
        {
            squad.Clear();
            Selection.ShowStructure(structure);
            Abilities.Clear();
            abilityPanel.gameObject.SetActive(false);
            BuildMenu.SetVisible(true);
            Debug.Log($"[HUD] Selección de estructura: {structure.DisplayName}");
        }

        public void SelectNothing()
        {
            squad.Clear();
            if (Selection) Selection.Clear();
            if (Abilities) Abilities.Clear();
            if (abilityPanel) abilityPanel.gameObject.SetActive(false);
            if (BuildMenu) BuildMenu.SetVisible(true);
        }
    }
}

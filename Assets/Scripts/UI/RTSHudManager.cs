using System;
using System.Collections.Generic;
using InterventionWars.Building;
using InterventionWars.CameraControl;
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
    /// Scale With Screen Size) con las zonas del GDD: barra superior de recursos y objetivos,
    /// minimapa y tarjeta del líder abajo a la izquierda, inspección inferior central y
    /// cuadrícula de acciones/construcción inferior derecha.
    /// <para>
    /// Estilo Halo Wars: placas redondeadas con sombra, selección por arrastre, escuadrón
    /// seleccionado al arrancar y órdenes de clic derecho (ver <see cref="SquadCommander"/>).
    /// </para>
    /// </summary>
    public class RTSHudManager : MonoBehaviour
    {
        public static RTSHudManager Instance { get; private set; }

        [Header("Comportamiento")]
        [SerializeField] private Key toggleHudKey = Key.H;
        [SerializeField] private bool logEvents = true;
        [SerializeField] private float alertDuration = 4f;
        [SerializeField] private float hintDuration = 16f;
        [Tooltip("Sólo se activa en escenas con ejército propio: evita derrotas falsas al inicio.")]
        [SerializeField] private bool enableDefeatCheck;

        public SelectionPanelUI Selection { get; private set; }
        public AbilityBarUI Abilities { get; private set; }
        public BuildMenuUI BuildMenu { get; private set; }
        public MinimapController Minimap { get; private set; }
        public PurificationModalUI PurificationModal { get; private set; }
        public VictoryDefeatModalUI EndModal { get; private set; }
        public Canvas Canvas { get; private set; }

        /// <summary>Escuadrón seleccionado: lo consulta <see cref="SquadCommander"/>.</summary>
        public IReadOnlyList<UnitStats> Squad => squad;
        public event Action SelectionChanged;

        private Text suppliesText, energyText, populationText, objectiveText, titleText, alertText;
        private Image alertBg, suppliesIcon, energyIcon;
        private RectTransform abilityPanel, buildPanel;
        private Button purifyButton;
        private float alertUntil, nextObjectiveRefresh, nextDefeatCheck;
        private float suppliesFlashUntil, energyFlashUntil;

        // Tarjeta del líder
        private RectTransform leaderCard;
        private Text leaderName, leaderStatus, leaderInitial, leaderHpText, leaderShieldText;
        private Image leaderHp, leaderShield, leaderPortrait;
        private RectTransform leaderShieldRow;
        private float nextLeaderRefresh;

        // Selección por arrastre
        private Image selectionBox;
        private bool dragging;
        private Vector2 dragStart;

        // Aviso de controles
        private RectTransform hintPanel;
        private Text hintText;
        private float hintUntil;

        private TacticalFeedback feedback;
        private UnitStats cachedHero;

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
            if (logEvents) Debug.Log("[HUD] HUD táctico construido (1920×1080, estilo Halo Wars)");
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

            BuildTopBar(root);
            BuildAlert(root);
            BuildMinimap(root);
            BuildLeaderCard(root);
            BuildSelectionPanel(root);
            BuildCommandPanels(root);
            BuildHint(root);
            BuildSelectionBox(root);

            // Modales
            PurificationModal = PurificationModalUI.Create(root);
            EndModal = VictoryDefeatModalUI.Create(root);

            feedback = FindAnyObjectByType<TacticalFeedback>();
            if (!feedback) feedback = gameObject.AddComponent<TacticalFeedback>();

            if (abilityPanel) abilityPanel.gameObject.SetActive(false);
            SetBuildPanel(false);
        }

        /// <summary>
        /// Muestra u oculta el panel de construcción completo. Sin ocultar la placa raíz el HUD deja
        /// un rectángulo azul vacío cuando el escuadrón está seleccionado y sólo se ven habilidades.
        /// </summary>
        private void SetBuildPanel(bool visible)
        {
            if (BuildMenu) BuildMenu.SetVisible(visible);
            if (buildPanel) buildPanel.gameObject.SetActive(visible);
        }

        private void ToggleBuildPanel()
        {
            bool wanted = !(buildPanel && buildPanel.gameObject.activeSelf);
            SetBuildPanel(wanted);
        }

        // -------------------------------------------------------------- BARRA TOP
        private void BuildTopBar(Transform root)
        {
            var topBar = UiKit.Stretch(root, "TopBar", 0f, 0f, 0f, 0f);
            topBar.anchorMin = new Vector2(0f, 1f);
            topBar.anchorMax = new Vector2(1f, 1f);
            topBar.pivot = new Vector2(0.5f, 1f);
            topBar.offsetMin = new Vector2(0f, -70f);
            topBar.offsetMax = Vector2.zero;
            UiKit.Decorate(topBar, new Color(0.035f, 0.055f, 0.085f, 0.96f), shadow: false, bordered: false);
            Strip(topBar, "TopEdge", 2f, new Color(0.32f, 0.56f, 0.80f, 0.5f), false);
            Strip(topBar, "BottomEdge", 1f, new Color(0.55f, 0.78f, 1f, 0.22f), true);

            var suppliesChip = Chip(topBar, "SuppliesChip", new Vector2(14f, 0f), new Vector2(206f, 44f), UiKit.SuppliedColor, "SUMINISTROS", out suppliesText);
            suppliesIcon = suppliesChip.Find("Icon").GetComponent<Image>();

            var energyChip = Chip(topBar, "EnergyChip", new Vector2(230f, 0f), new Vector2(206f, 44f), UiKit.EnergyColor, "ENERGÍA", out energyText);
            energyIcon = energyChip.Find("Icon").GetComponent<Image>();

            var popChip = Chip(topBar, "PopulationChip", new Vector2(446f, 0f), new Vector2(170f, 44f), UiKit.AccentColor, "POBLACIÓN", out populationText);

            var titleRT = UiKit.Anchor(topBar, "Title", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, 12f), new Vector2(760f, 24f));
            titleText = UiKit.Label(titleRT, "INTERVENTION WARS", 19, UiKit.AccentColor, TextAnchor.MiddleCenter, FontStyle.Bold);

            var objRT = UiKit.Anchor(topBar, "Objective", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, -13f), new Vector2(820f, 22f));
            objectiveText = UiKit.Label(objRT, "—", 13, UiKit.TextColor, TextAnchor.MiddleCenter);

            purifyButton = UiKit.Button(topBar, "PURIFICAR", new Color(0.16f, 0.30f, 0.44f, 0.98f), 13, out Text purifyLabel);
            var purifyRT = purifyButton.GetComponent<RectTransform>();
            purifyRT.anchorMin = purifyRT.anchorMax = new Vector2(1f, 0.5f);
            purifyRT.pivot = new Vector2(1f, 0.5f);
            purifyRT.anchoredPosition = new Vector2(-16f, 0f);
            purifyRT.sizeDelta = new Vector2(150f, 36f);
            purifyButton.onClick.AddListener(OpenPurificationModal);
        }

        /// <summary>Chip de recurso: rombo de color + rótulo pequeño + valor grande.</summary>
        private RectTransform Chip(Transform parent, string name, Vector2 position, Vector2 size, Color accent, string caption, out Text value)
        {
            var chip = UiKit.Plate(parent, name, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), position, size,
                                   new Color(0.10f, 0.14f, 0.20f, 0.85f), shadow: false, bordered: false);

            var iconRT = UiKit.Anchor(chip, "Icon", new Vector2(0f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(22f, 0f), new Vector2(20f, 20f));
            var icon = iconRT.gameObject.AddComponent<Image>();
            icon.sprite = UiKit.PanelSprite;
            icon.type = Image.Type.Sliced;
            icon.color = accent;
            icon.raycastTarget = false;
            iconRT.localRotation = Quaternion.Euler(0f, 0f, 45f);

            var capRT = UiKit.Anchor(chip, "Caption", new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(42f, 9f), new Vector2(size.x - 50f, 12f));
            UiKit.Label(capRT, caption, 9, new Color(0.70f, 0.80f, 0.94f, 1f), TextAnchor.MiddleLeft, FontStyle.Bold);

            var valRT = UiKit.Anchor(chip, "Value", new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(42f, -8f), new Vector2(size.x - 50f, 22f));
            value = UiKit.Label(valRT, "0", 17, Color.white, TextAnchor.MiddleLeft, FontStyle.Bold);
            return chip;
        }

        /// <summary>Franja horizontal de 1-2 px (filo superior/inferior de una placa).</summary>
        private static RectTransform Strip(RectTransform parent, string name, float height, Color color, bool atBottom)
        {
            var rt = UiKit.Stretch(parent, name, 0f, 0f, 0f, 0f);
            rt.anchorMin = new Vector2(0f, atBottom ? 0f : 1f);
            rt.anchorMax = new Vector2(1f, atBottom ? 0f : 1f);
            rt.pivot = new Vector2(0.5f, atBottom ? 0f : 1f);
            rt.offsetMin = new Vector2(0f, atBottom ? 0f : -height);
            rt.offsetMax = new Vector2(0f, atBottom ? height : 0f);

            var img = rt.gameObject.AddComponent<Image>();
            img.color = color;
            img.raycastTarget = false;
            return rt;
        }

        private void BuildAlert(Transform root)
        {
            var alertRT = UiKit.Plate(root, "Alert", new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -82f),
                                      new Vector2(900f, 46f), new Color(0.42f, 0.09f, 0.09f, 0.94f));
            alertBg = alertRT.GetComponent<Image>();
            Strip(alertRT, "AlertEdge", 2f, new Color(1f, 0.45f, 0.35f, 0.9f), false);

            var labelRT = UiKit.Stretch(alertRT, "Label", 16f, 16f, 0f, 0f);
            alertText = UiKit.Label(labelRT, "ALERTA", 17, Color.white, TextAnchor.MiddleCenter, FontStyle.Bold);
            alertRT.gameObject.SetActive(false);
        }

        private void BuildMinimap(Transform root)
        {
            var minimapRT = UiKit.Plate(root, "MinimapPanel", new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(16f, 16f),
                                        new Vector2(260f, 260f), UiKit.PanelColor);
            // Sin color: el frame no debe llevar Image, porque MinimapController le añade un RawImage
            // y un GameObject sólo admite un Graphic (si no, AddComponent<RawImage> devuelve null).
            var minimapFrame = UiKit.Stretch(minimapRT, "MinimapImage", 8f, 8f, 30f, 8f);
            Minimap = minimapRT.gameObject.AddComponent<MinimapController>();
            Minimap.Build(minimapFrame);

            var captionRT = UiKit.Anchor(minimapRT, "Caption", new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(12f, 8f), new Vector2(200f, 18f));
            UiKit.Header(captionRT, "MAPA TÁCTICO", 12);

            var coordRT = UiKit.Anchor(minimapRT, "CaptionRight", new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-12f, 8f), new Vector2(60f, 18f));
            UiKit.Label(coordRT, "N ▲", 11, UiKit.NeutralColor, TextAnchor.MiddleRight, FontStyle.Bold);
        }

        /// <summary>Tarjeta del líder sobre el minimapa: retrato, nombre, estado, HP y escudo.</summary>
        private void BuildLeaderCard(Transform root)
        {
            leaderCard = UiKit.Plate(root, "LeaderCard", new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(16f, 288f),
                                     new Vector2(260f, 96f), UiKit.PanelColor);

            var portraitRT = UiKit.Plate(leaderCard, "Portrait", new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(10f, -10f),
                                         new Vector2(70f, 70f), new Color(0.10f, 0.20f, 0.28f, 0.98f), shadow: false);
            leaderPortrait = portraitRT.GetComponent<Image>();

            var initialRT = UiKit.Stretch(portraitRT, "Initial", 0f, 0f, 0f, 0f);
            leaderInitial = UiKit.Label(initialRT, "M", 34, UiKit.AccentColor, TextAnchor.MiddleCenter, FontStyle.Bold);

            var nameRT = UiKit.Anchor(leaderCard, "Name", new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(90f, -10f), new Vector2(160f, 20f));
            leaderName = UiKit.Label(nameRT, "SIN HÉROE", 14, UiKit.AccentColor, TextAnchor.MiddleLeft, FontStyle.Bold);

            var statusRT = UiKit.Anchor(leaderCard, "Status", new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(90f, -30f), new Vector2(160f, 14f));
            leaderStatus = UiKit.Label(statusRT, "—", 10, UiKit.NeutralColor, TextAnchor.MiddleLeft, FontStyle.Bold);

            leaderHp = UiKit.Gauge(leaderCard, "HpBack", new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(90f, -48f),
                                   new Vector2(160f, 14f), UiKit.AllyColor, out _, out leaderHpText, 10);

            leaderShield = UiKit.Gauge(leaderCard, "ShieldBack", new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(90f, -66f),
                                       new Vector2(160f, 9f), UiKit.SuppliedColor, out _, out leaderShieldText, 9);
            leaderShieldRow = leaderShield.transform.parent as RectTransform;

            var keyRT = UiKit.Anchor(leaderCard, "Hotkey", new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(90f, 6f), new Vector2(160f, 12f));
            UiKit.Label(keyRT, "C · CENTRAR EN EL HÉROE", 9, new Color(0.6f, 0.72f, 0.86f, 1f), TextAnchor.MiddleLeft);
        }

        private void BuildSelectionPanel(Transform root)
        {
            var selectionRT = UiKit.Plate(root, "SelectionPanel", new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 16f),
                                          new Vector2(560f, 118f), UiKit.PanelColor);
            Selection = selectionRT.gameObject.AddComponent<SelectionPanelUI>();
            Selection.Build(selectionRT);
        }

        private void BuildCommandPanels(Transform root)
        {
            buildPanel = UiKit.Plate(root, "BuildMenuPanel", new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-16f, 330f),
                                     new Vector2(320f, 240f), UiKit.PanelColor);
            BuildMenu = buildPanel.gameObject.AddComponent<BuildMenuUI>();
            BuildMenu.Build(buildPanel);

            abilityPanel = UiKit.Plate(root, "AbilityPanel", new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-16f, 16f),
                                       new Vector2(320f, 300f), UiKit.PanelColor);
            Abilities = abilityPanel.gameObject.AddComponent<AbilityBarUI>();
            Abilities.Build(abilityPanel);
        }

        private void BuildHint(Transform root)
        {
            hintPanel = UiKit.Plate(root, "Hint", new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 148f),
                                    new Vector2(760f, 34f), new Color(0.05f, 0.09f, 0.13f, 0.85f), shadow: false);

            var textRT = UiKit.Stretch(hintPanel, "Label", 12f, 12f, 0f, 0f);
            hintText = UiKit.Label(textRT,
                "CLIC IZQ seleccionar  ·  ARRASTRA para varios  ·  CLIC DER mover / atacar  ·  ESPACIO seguir al héroe  ·  C centrar",
                12, new Color(0.80f, 0.88f, 1f, 1f), TextAnchor.MiddleCenter);

            hintUntil = Time.time + hintDuration;
        }

        private void BuildSelectionBox(Transform root)
        {
            var boxRT = UiKit.Rect(root, "SelectionBox");
            boxRT.anchorMin = boxRT.anchorMax = new Vector2(0.5f, 0.5f);
            boxRT.pivot = Vector2.zero;
            boxRT.anchoredPosition = Vector2.zero;
            boxRT.sizeDelta = Vector2.zero;

            selectionBox = boxRT.gameObject.AddComponent<Image>();
            selectionBox.color = new Color(0.40f, 0.85f, 1f, 0.14f);
            selectionBox.raycastTarget = false;

            var outline = boxRT.gameObject.AddComponent<Outline>();
            outline.effectColor = new Color(0.45f, 0.90f, 1f, 0.85f);
            outline.effectDistance = new Vector2(1.5f, 1.5f);

            boxRT.gameObject.SetActive(false);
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
            suppliesText.text = $"{rm.Supplies:F0}";
            energyText.text = $"{rm.Energy:F0}";
            RefreshPopulation();
            suppliesText.color = Time.time < suppliesFlashUntil ? UiKit.DangerColor : Color.white;
            energyText.color = Time.time < energyFlashUntil ? UiKit.DangerColor : Color.white;
            if (suppliesIcon) suppliesIcon.color = Time.time < suppliesFlashUntil ? UiKit.DangerColor : UiKit.SuppliedColor;
            if (energyIcon) energyIcon.color = Time.time < energyFlashUntil ? UiKit.DangerColor : UiKit.EnergyColor;
        }

        /// <summary>
        /// Población mostrada: el total vivo en el mapa manda sobre el contador de producción, para
        /// que el escuadrón desplegado al arrancar no aparezca como 0/60.
        /// </summary>
        private void RefreshPopulation()
        {
            var rm = ResourceManager.Instance;
            if (!rm || !populationText) return;

            int alive = 0;
            foreach (var unit in UnitStats.All)
                if (unit && !unit.IsDead && unit.Faction == Faction.Coalition) alive++;

            populationText.text = $"{Mathf.Max(rm.PopulationUsed, alive)}/{rm.PopulationCap}";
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

            if (Time.time >= nextLeaderRefresh)
            {
                nextLeaderRefresh = Time.time + 0.15f;
                RefreshLeaderCard();
            }

            FadeHint();
            HandleSelectionInput();

            if (Time.time >= nextDefeatCheck)
            {
                nextDefeatCheck = Time.time + 1f;
                foreach (var u in UnitStats.All)
                    if (u && !u.IsDead && u.Faction == Faction.Coalition) { hadArmy = true; break; }
                CheckDefeat();
            }
        }

        private void FadeHint()
        {
            if (!hintPanel || !hintPanel.gameObject.activeSelf) return;
            float remaining = hintUntil - Time.time;
            if (remaining <= 0f) { hintPanel.gameObject.SetActive(false); return; }

            // Se desvanece en el último segundo.
            float alpha = Mathf.Clamp01(remaining);
            var image = hintPanel.GetComponent<Image>();
            if (image)
            {
                var c = image.color;
                c.a = 0.85f * alpha;
                image.color = c;
            }
            if (hintText)
            {
                var c = hintText.color;
                c.a = alpha;
                hintText.color = c;
            }
        }

        private void RefreshLeaderCard()
        {
            var leader = SquadLeader.Instance;
            var hero = leader ? leader.GetComponent<UnitStats>() : null;
            if (hero != cachedHero) cachedHero = hero;

            if (!leaderCard) return;
            if (!hero)
            {
                leaderCard.gameObject.SetActive(false);
                return;
            }
            if (!leaderCard.gameObject.activeSelf) leaderCard.gameObject.SetActive(true);

            leaderName.text = hero.DisplayName.ToUpperInvariant();
            leaderInitial.text = string.IsNullOrEmpty(hero.DisplayName) ? "?" : hero.DisplayName.Substring(0, 1).ToUpperInvariant();

            float hp = hero.MaxHealth > 0f ? hero.CurrentHealth / hero.MaxHealth : 0f;
            UiKit.SetBar(leaderHp, Mathf.Clamp01(hp));
            leaderHp.color = hp > 0.5f ? UiKit.AllyColor : hp > 0.25f ? UiKit.AccentColor : UiKit.DangerColor;
            leaderHpText.text = $"{hero.CurrentHealth:F0} / {hero.MaxHealth:F0}";

            bool hasShield = hero.MaxShield > 0f || hero.CurrentShield > 0f;
            if (leaderShieldRow) leaderShieldRow.gameObject.SetActive(hasShield);
            if (hasShield)
            {
                float shield = hero.MaxShield > 0f ? hero.CurrentShield / hero.MaxShield : 1f;
                UiKit.SetBar(leaderShield, Mathf.Clamp01(shield));
                leaderShieldText.text = $"{hero.CurrentShield:F0}";
            }

            var combat = hero.GetComponent<UnitCombat>();
            if (hero.IsDead)
            {
                leaderStatus.text = "CAÍDO";
                leaderStatus.color = UiKit.DangerColor;
                leaderPortrait.color = new Color(0.25f, 0.10f, 0.10f, 0.98f);
            }
            else if (combat && combat.Target)
            {
                leaderStatus.text = $"EN COMBATE · {combat.Target.DisplayName}";
                leaderStatus.color = UiKit.DangerColor;
                leaderPortrait.color = new Color(0.26f, 0.16f, 0.14f, 0.98f);
            }
            else
            {
                leaderStatus.text = "EN POSICIÓN · ESCUADRÓN LISTO";
                leaderStatus.color = UiKit.AllyColor;
                leaderPortrait.color = new Color(0.10f, 0.20f, 0.28f, 0.98f);
            }

            // La población cambia al morir o producir unidades, no sólo al gastar recursos.
            RefreshPopulation();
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

        // -------------------------------------------------------------- SELECCIÓN
        private void HandleSelectionInput()
        {
            var kb = Keyboard.current;
            var mouse = Mouse.current;

            if (kb != null)
            {
                if (kb.escapeKey.wasPressedThisFrame) SelectNothing();
                if (kb.bKey.wasPressedThisFrame) ToggleBuildPanel();
                if (kb.cKey.wasPressedThisFrame) CenterOnHero();
            }

            if (mouse == null) return;

            bool overUI = EventSystem.current && EventSystem.current.IsPointerOverGameObject();
            bool placing = BuildingSystem.Instance && BuildingSystem.Instance.IsPlacing;

            if (mouse.leftButton.wasPressedThisFrame)
            {
                dragStart = mouse.position.ReadValue();
                dragging = !overUI && !placing;
            }

            if (dragging && mouse.leftButton.isPressed)
            {
                Vector2 now = mouse.position.ReadValue();
                if (Vector2.Distance(now, dragStart) > 10f) UpdateSelectionBox(dragStart, now);
            }

            if (!mouse.leftButton.wasReleasedThisFrame || !dragging) return;

            dragging = false;
            if (selectionBox) selectionBox.gameObject.SetActive(false);

            Vector2 end = mouse.position.ReadValue();
            bool additive = kb != null && kb.leftShiftKey.isPressed;

            if (Vector2.Distance(end, dragStart) < 12f) ClickSelect(end, additive);
            else BoxSelect(dragStart, end, additive);
        }

        private void UpdateSelectionBox(Vector2 from, Vector2 to)
        {
            if (!selectionBox) return;
            var canvasRect = Canvas.GetComponent<RectTransform>();

            RectTransformUtility.ScreenPointToLocalPointInRectangle(canvasRect, from, null, out Vector2 a);
            RectTransformUtility.ScreenPointToLocalPointInRectangle(canvasRect, to, null, out Vector2 b);

            var box = selectionBox.rectTransform;
            box.anchoredPosition = new Vector2(Mathf.Min(a.x, b.x), Mathf.Min(a.y, b.y));
            box.sizeDelta = new Vector2(Mathf.Abs(a.x - b.x), Mathf.Abs(a.y - b.y));
            if (!box.gameObject.activeSelf) box.gameObject.SetActive(true);
        }

        private void ClickSelect(Vector2 screen, bool additive)
        {
            var cam = Camera.main;
            if (!cam) return;

            Ray ray = cam.ScreenPointToRay(screen);
            if (!Physics.Raycast(ray, out RaycastHit hit, 4000f)) { SelectNothing(); return; }

            var structure = hit.collider.GetComponentInParent<BuildableStructure>();
            var unit = hit.collider.GetComponentInParent<UnitStats>();

            if (unit && !unit.IsDead)
            {
                SelectUnit(unit, additive);
                return;
            }
            if (structure) { SelectStructure(structure); return; }
            SelectNothing();
        }

        /// <summary>Selección por caja: unidades aliadas cuya posición cae dentro del rectángulo.</summary>
        private void BoxSelect(Vector2 from, Vector2 to, bool additive)
        {
            var cam = Camera.main;
            if (!cam) return;

            var rect = Rect.MinMaxRect(Mathf.Min(from.x, to.x), Mathf.Min(from.y, to.y), Mathf.Max(from.x, to.x), Mathf.Max(from.y, to.y));
            var found = new List<UnitStats>();

            foreach (var unit in UnitStats.All)
            {
                if (!unit || unit.IsDead || unit.Faction != Faction.Coalition) continue;
                Vector3 screen = cam.WorldToScreenPoint(unit.transform.position);
                if (screen.z <= 0f) continue;
                if (rect.Contains(new Vector2(screen.x, screen.y))) found.Add(unit);
            }

            if (found.Count == 0)
            {
                if (!additive) SelectNothing();
                return;
            }

            SelectSquad(found, additive);
        }

        private void CenterOnHero()
        {
            var leader = SquadLeader.Instance;
            if (!leader) return;
            leader.FocusCamera();
            SelectSquad(leader.Squad);
            ShowAlert("CÁMARA CENTRADA EN EL HÉROE");
        }

        public void SelectUnit(UnitStats unit, bool additive = false)
        {
            if (!unit) return;
            if (!additive) squad.Clear();
            if (!squad.Contains(unit)) squad.Add(unit);
            ApplySelection();
            Debug.Log($"[HUD] Selección: {unit.DisplayName} (escuadrón {squad.Count})");
        }

        /// <summary>Selecciona un conjunto de unidades de golpe (arrastre, atajo o inicio de nivel).</summary>
        public void SelectSquad(IReadOnlyList<UnitStats> units, bool additive = false)
        {
            if (units == null) return;
            if (!additive) squad.Clear();

            for (int i = 0; i < units.Count; i++)
                if (units[i] && !units[i].IsDead && !squad.Contains(units[i])) squad.Add(units[i]);

            ApplySelection();
        }

        public void SelectStructure(BuildableStructure structure)
        {
            squad.Clear();
            Selection.ShowStructure(structure);
            Abilities.Clear();
            if (abilityPanel) abilityPanel.gameObject.SetActive(false);
            SetBuildPanel(true);
            feedback?.ShowSelection(squad);
            SelectionChanged?.Invoke();
            Debug.Log($"[HUD] Selección de estructura: {structure.DisplayName}");
        }

        public void SelectNothing()
        {
            squad.Clear();
            if (Selection) Selection.Clear();
            if (Abilities) Abilities.Clear();
            if (abilityPanel) abilityPanel.gameObject.SetActive(false);
            SetBuildPanel(true);
            feedback?.ClearRings();
            SelectionChanged?.Invoke();
        }

        private void ApplySelection()
        {
            if (squad.Count == 0) { SelectNothing(); return; }

            if (Selection) Selection.ShowSquad(squad);

            UnitStats hero = null;
            for (int i = 0; i < squad.Count; i++)
                if (squad[i] && squad[i].GetComponent<UnitAbilityCaster>()) { hero = squad[i]; break; }

            if (hero)
            {
                Abilities.BindHero(hero);
                SetBuildPanel(false);
                if (abilityPanel) abilityPanel.gameObject.SetActive(true);
            }
            else
            {
                Abilities.Clear();
                if (abilityPanel) abilityPanel.gameObject.SetActive(false);
                SetBuildPanel(true);
            }

            feedback?.ShowSelection(squad);
            SelectionChanged?.Invoke();
        }
    }
}

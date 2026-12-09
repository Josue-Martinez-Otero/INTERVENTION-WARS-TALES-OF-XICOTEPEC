using InterventionWars.Building;
using InterventionWars.Economy;
using InterventionWars.Objectives;
using InterventionWars.UI;
using InterventionWars.Units;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace InterventionWars.DebugTools
{
    /// <summary>
    /// GDD §06: extensión del menú de depuración (tecla F2) del panel F1. Inyección de
    /// recursos, Fast Build, simuladores de objetivo de nivel y atajos de construcción y
    /// producción para validar la rama de economía sin esperas.
    /// </summary>
    public class EconomyDebugPanel : MonoBehaviour
    {
        [SerializeField] private Key toggleKey = Key.F2;
        [SerializeField] private bool visibleOnStart;

        private GameObject panelRoot;
        private GameObject floatingButton;
        private Text statusText;
        private Text fastBuildLabel;
        private float nextStatus;

        private void Awake()
        {
            BuildUI();
            panelRoot.SetActive(visibleOnStart);
            floatingButton.SetActive(!visibleOnStart);
        }

        private void Update()
        {
            var kb = Keyboard.current;
            if (kb != null && kb[toggleKey].wasPressedThisFrame)
            {
                bool open = !panelRoot.activeSelf;
                panelRoot.SetActive(open);
                floatingButton.SetActive(!open);
                if (open) RefreshStatus();
            }
            if (panelRoot.activeSelf && Time.time >= nextStatus)
            {
                nextStatus = Time.time + 0.5f;
                RefreshStatus();
            }
        }

        // ------------------------------------------------------------------ UI
        private void BuildUI()
        {
            var canvasGO = new GameObject("EconomyDebugCanvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            canvasGO.transform.SetParent(transform, false);
            var canvas = canvasGO.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 520;
            var scaler = canvasGO.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;

            // Botón flotante (visible con el panel cerrado)
            var fb = UiKit.Button(canvasGO.transform, "ECON (F2)", new Color(0.18f, 0.28f, 0.4f, 0.95f), 13, out Text fbLabel);
            var fbRT = fb.GetComponent<RectTransform>();
            fbRT.anchorMin = fbRT.anchorMax = new Vector2(1f, 1f);
            fbRT.pivot = new Vector2(1f, 1f);
            fbRT.anchoredPosition = new Vector2(-16f, -78f);
            fbRT.sizeDelta = new Vector2(130f, 32f);
            fb.onClick.AddListener(() => { panelRoot.SetActive(true); floatingButton.SetActive(false); RefreshStatus(); });
            floatingButton = fb.gameObject;

            // Panel
            panelRoot = new GameObject("EconomyPanel", typeof(Image), typeof(VerticalLayoutGroup), typeof(ContentSizeFitter));
            panelRoot.transform.SetParent(canvasGO.transform, false);
            var rt = panelRoot.GetComponent<RectTransform>();
            rt.anchorMin = rt.anchorMax = new Vector2(1f, 1f);
            rt.pivot = new Vector2(1f, 1f);
            rt.anchoredPosition = new Vector2(-16f, -120f);
            rt.sizeDelta = new Vector2(360f, 600f);
            panelRoot.GetComponent<Image>().color = new Color(0.05f, 0.07f, 0.1f, 0.94f);

            var vlg = panelRoot.GetComponent<VerticalLayoutGroup>();
            vlg.padding = new RectOffset(10, 10, 10, 10);
            vlg.spacing = 4f;
            vlg.childForceExpandHeight = false;
            vlg.childForceExpandWidth = true;
            vlg.childControlHeight = true;
            vlg.childControlWidth = true;
            panelRoot.GetComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            AddLabel("INTERVENTION WARS — DEBUG ECONOMÍA", 16, new Color(1f, 0.85f, 0.4f));
            statusText = AddLabel(string.Empty, 12, new Color(0.7f, 0.9f, 1f));

            AddLabel("— Recursos —", 14, Color.white);
            AddButton("+500 Suministros", () => DebugResources(+500f, 0f));
            AddButton("+500 Energía", () => DebugResources(0f, +500f));
            AddButton("+1000 Suministros / +500 Energía", () => DebugResources(1000f, 500f));

            AddLabel("— Tiempos —", 14, Color.white);
            var fbToggle = AddButton("Fast Build: OFF", () => ToggleFastBuild(), out fastBuildLabel);

            AddLabel("— Simuladores de objetivo —", 14, Color.white);
            AddButton("Completar hackeo de inhibidor", ForceInhibitor);
            AddButton("Abrir modal de purificación (N2)", OpenPurification);
            AddButton("Destruir generador del escudo (N3)", DestroyShieldGenerator);
            AddButton("Completar objetivo del nivel", CompleteObjective);

            AddLabel("— Construcción y producción —", 14, Color.white);
            AddButton("Colocar Centro de Mando delante", () => QuickPlace(StructureKind.CommandCenter));
            AddButton("Colocar Barracones delante", () => QuickPlace(StructureKind.Barracks));
            AddButton("Colocar Torreta delante", () => QuickPlace(StructureKind.Turret));
            AddButton("Producir 1 unidad al instante", ProductionBurst);

            AddLabel("F2 para cerrar · F1 = panel de mapa", 12, new Color(0.7f, 0.7f, 0.7f));
        }

        private Text AddLabel(string text, int size, Color color)
        {
            var go = new GameObject("Label", typeof(Text), typeof(LayoutElement));
            go.transform.SetParent(panelRoot.transform, false);
            var t = go.GetComponent<Text>();
            t.text = text;
            t.font = UiKit.DefaultFont;
            t.fontSize = size;
            t.color = color;
            t.horizontalOverflow = HorizontalWrapMode.Wrap;
            t.verticalOverflow = VerticalWrapMode.Overflow;
            go.GetComponent<LayoutElement>().minHeight = size + 4f;
            return t;
        }

        private Button AddButton(string label, UnityEngine.Events.UnityAction action)
        {
            return AddButton(label, action, out _);
        }

        private Button AddButton(string label, UnityEngine.Events.UnityAction action, out Text text)
        {
            var go = new GameObject("Button", typeof(Image), typeof(Button), typeof(LayoutElement));
            go.transform.SetParent(panelRoot.transform, false);
            go.GetComponent<Image>().color = new Color(0.16f, 0.22f, 0.3f, 0.95f);
            go.GetComponent<LayoutElement>().minHeight = 28f;
            var btn = go.GetComponent<Button>();
            btn.targetGraphic = go.GetComponent<Image>();
            btn.onClick.AddListener(action);

            var txtGO = new GameObject("Text", typeof(Text));
            txtGO.transform.SetParent(go.transform, false);
            var txt = txtGO.GetComponent<Text>();
            txt.text = label;
            txt.font = UiKit.DefaultFont;
            txt.fontSize = 13;
            txt.color = Color.white;
            txt.alignment = TextAnchor.MiddleLeft;
            var trt = txtGO.GetComponent<RectTransform>();
            trt.anchorMin = Vector2.zero;
            trt.anchorMax = Vector2.one;
            trt.offsetMin = new Vector2(8f, 0f);
            trt.offsetMax = new Vector2(-4f, 0f);
            text = txt;
            return btn;
        }

        // -------------------------------------------------------------- ACTIONS
        private void DebugResources(float supplies, float energy)
        {
            if (!ResourceManager.Instance) { SetStatus("No hay ResourceManager en la escena"); return; }
            if (supplies > 0f) ResourceManager.Instance.DebugInjectSupplies(supplies);
            if (energy > 0f) ResourceManager.Instance.DebugInjectEnergy(energy);
            SetStatus($"+{supplies:F0} Sum / +{energy:F0} Ene");
        }

        private void ToggleFastBuild()
        {
            if (!ResourceManager.Instance) { SetStatus("No hay ResourceManager en la escena"); return; }
            ResourceManager.Instance.ToggleFastBuild();
            if (fastBuildLabel) fastBuildLabel.text = $"Fast Build: {(ResourceManager.Instance.FastBuild ? "ON (0.5 s)" : "OFF")}";
            SetStatus($"Fast Build {(ResourceManager.Instance.FastBuild ? "activado" : "desactivado")}");
        }

        private void ForceInhibitor()
        {
            foreach (var node in InhibitorCaptureNode.All)
            {
                if (!node || node.IsCaptured) continue;
                node.DebugForceComplete();
                SetStatus($"Inhibidor '{node.InhibitorName}' hackeado (debug)");
                return;
            }
            SetStatus("No quedan inhibidores por completar en esta escena");
        }

        private void OpenPurification()
        {
            var hud = RTSHudManager.Instance ? RTSHudManager.Instance : FindAnyObjectByType<RTSHudManager>();
            if (hud) { hud.OpenPurificationModal(); SetStatus("Modal de purificación abierto"); return; }
            var purifier = FindAnyObjectByType<WaterPurifierMinigame>();
            if (purifier) { purifier.DebugFill(3); SetStatus("Estación llenada (sin HUD para el modal)"); return; }
            SetStatus("Esta escena no tiene estación de purificación");
        }

        private void DestroyShieldGenerator()
        {
            var shield = FindAnyObjectByType<GravitonShieldController>();
            if (!shield) { SetStatus("Esta escena no tiene Escudo de Gravitones"); return; }
            bool ok = shield.DestroyNextGenerator();
            SetStatus(ok ? $"Generador destruido — integridad {shield.Integrity:P0}" : "No quedan generadores en pie");
        }

        private void CompleteObjective()
        {
            var mission = FindAnyObjectByType<MissionObjectiveManager>();
            if (!mission) { SetStatus("No hay MissionObjectiveManager"); return; }
            mission.DebugCompleteObjective();
            SetStatus($"Objetivo simulado: {(mission.IsComplete ? "CUMPLIDO" : mission.Summary)}");
        }

        private void QuickPlace(StructureKind kind)
        {
            var building = BuildingSystem.Instance ? BuildingSystem.Instance : FindAnyObjectByType<BuildingSystem>();
            if (!building) { SetStatus("No hay BuildingSystem en la escena"); return; }
            if (ResourceManager.Instance) { ResourceManager.Instance.DebugInjectSupplies(600f); ResourceManager.Instance.DebugInjectEnergy(400f); }

            int index = -1;
            for (int i = 0; i < building.CatalogCount(); i++)
            {
                var prefab = building.Catalog[i];
                var s = prefab ? prefab.GetComponent<BuildableStructure>() : null;
                if (s && s.Kind == kind) { index = i; break; }
            }
            if (index < 0) { SetStatus($"'{kind}' no está en el catálogo"); return; }

            var cam = Camera.main;
            Vector3 point = cam ? cam.transform.position + cam.transform.forward * 30f : Vector3.zero;
            point.y = 0f;
            if (Terrain.activeTerrain) point.y = Terrain.activeTerrain.SampleHeight(point) + Terrain.activeTerrain.transform.position.y;

            var placed = building.PlaceImmediate(index, point);
            SetStatus(placed ? $"{placed.DisplayName} colocada en {point} (debug)" : $"No se pudo colocar {kind}");
        }

        private void ProductionBurst()
        {
            var queue = FindAnyObjectByType<UnitProductionQueue>();
            if (!queue) { SetStatus("No hay estructura con cola de producción (construye Barracones)"); return; }
            bool ok = queue.Enqueue(0);
            if (!ok) { SetStatus("El Barracones aún no está operativo o faltan recursos"); return; }
            queue.ForceCompleteCurrent();
            SetStatus($"Unidad '{queue.CurrentName}' producida al instante (debug)");
        }

        private void RefreshStatus()
        {
            if (!statusText) return;
            var rm = ResourceManager.Instance;
            var mission = FindAnyObjectByType<MissionObjectiveManager>();
            string res = rm ? $"{rm.Supplies:F0} Sum · {rm.Energy:F0} Ene · Pob {rm.PopulationUsed}/{rm.PopulationCap}" : "sin ResourceManager";
            string obj = mission ? mission.Summary : "—";
            statusText.text = $"{res}\n{obj}";
            if (fastBuildLabel && rm) fastBuildLabel.text = $"Fast Build: {(rm.FastBuild ? "ON (0.5 s)" : "OFF")}";
        }

        private void SetStatus(string message)
        {
            if (statusText) statusText.text = message;
            Debug.Log($"[EconomyDebug] {message}");
        }
    }
}

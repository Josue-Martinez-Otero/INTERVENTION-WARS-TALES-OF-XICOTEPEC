using InterventionWars.Economy;
using UnityEngine;
using UnityEngine.UI;

namespace InterventionWars.UI
{
    /// <summary>
    /// GDD §04.2 / §05: modal de Purificación y Filtrado del Nivel 2. Reparte los contenedores
    /// de plasma entre las tres ramas tecnológicas (Blindaje, Munición, Infraestructura).
    /// </summary>
    public class PurificationModalUI : MonoBehaviour
    {
        private WaterPurifierMinigame purifier;
        private RectTransform window;
        private Text containersText, hintText, titleText;
        private readonly Text[] branchLevel = new Text[3];
        private readonly Button[] branchButtons = new Button[3];

        private static readonly string[] BranchNames = { "Blindaje Reforzado", "Munición Perforante", "Infraestructura Rápida" };
        private static readonly string[] BranchEffect = { "+20 % resistencia a plasma", "+20 % daño a barcazas y guardianes", "−25 % coste y tiempo de defensas" };

        public bool IsOpen => window && window.gameObject.activeSelf;

        private bool built;

        private void Awake() => Build();

        public static PurificationModalUI Create(Transform canvasRoot)
        {
            var go = new GameObject("PurificationModal", typeof(RectTransform));
            go.transform.SetParent(canvasRoot, false);
            var modal = go.AddComponent<PurificationModalUI>();
            modal.Build();
            return modal;
        }

        public void Build()
        {
            if (built) return;
            built = true;

            var self = (RectTransform)transform;
            self.anchorMin = Vector2.zero;
            self.anchorMax = Vector2.one;
            self.offsetMin = Vector2.zero;
            self.offsetMax = Vector2.zero;

            var overlay = gameObject.AddComponent<Image>();
            overlay.color = new Color(0f, 0f, 0f, 0.62f);

            var winRT = UiKit.Anchor(transform, "Window", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(640f, 430f), new Color(0.07f, 0.1f, 0.14f, 0.98f));
            window = winRT;

            var titleRT = UiKit.Anchor(winRT, "Title", new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(18f, -14f), new Vector2(600f, 30f));
            titleText = UiKit.Label(titleRT, "ESTACIÓN DE PURIFICACIÓN Y FILTRADO", 20, UiKit.AccentColor, TextAnchor.MiddleLeft, FontStyle.Bold);

            var contRT = UiKit.Anchor(winRT, "Containers", new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(18f, -46f), new Vector2(600f, 22f));
            containersText = UiKit.Label(contRT, "Contenedores purificados: 0", 15, UiKit.TextColor, TextAnchor.MiddleLeft);

            for (int i = 0; i < 3; i++)
            {
                int index = i;
                var btn = UiKit.Button(winRT, BranchNames[i], UiKit.PanelAccent, 14, out Text label);
                var rt = btn.GetComponent<RectTransform>();
                rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
                rt.pivot = new Vector2(0f, 1f);
                rt.anchoredPosition = new Vector2(18f, -78f - i * 78f);
                rt.sizeDelta = new Vector2(604f, 68f);
                label.alignment = TextAnchor.MiddleLeft;
                label.text = BranchNames[i];
                label.rectTransform.offsetMin = new Vector2(12f, 18f);

                var levelRT = UiKit.Anchor(rt, "Level", new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(12f, 6f), new Vector2(580f, 18f));
                branchLevel[i] = UiKit.Label(levelRT, string.Empty, 12, UiKit.SuppliedColor, TextAnchor.MiddleLeft);

                btn.onClick.AddListener(() => OnBranch(index));
                branchButtons[i] = btn;
            }

            var hintRT = UiKit.Anchor(winRT, "Hint", new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(18f, 56f), new Vector2(470f, 20f));
            hintText = UiKit.Label(hintRT, "Cada contenedor sube un nivel de la rama elegida.", 12, UiKit.NeutralColor, TextAnchor.MiddleLeft);

            var close = UiKit.Button(winRT, "CERRAR", new Color(0.35f, 0.2f, 0.2f, 0.95f), 15, out Text closeLabel);
            var closeRT = close.GetComponent<RectTransform>();
            closeRT.anchorMin = closeRT.anchorMax = new Vector2(1f, 0f);
            closeRT.pivot = new Vector2(1f, 0f);
            closeRT.anchoredPosition = new Vector2(-18f, 14f);
            closeRT.sizeDelta = new Vector2(140f, 34f);
            close.onClick.AddListener(Hide);

            Hide();
        }

        public void Open(WaterPurifierMinigame target)
        {
            purifier = target ? target : FindAnyObjectByType<WaterPurifierMinigame>();
            gameObject.SetActive(true);
            window.gameObject.SetActive(true);
            if (purifier) purifier.Open();
            Refresh();
            Debug.Log("[HUD] Modal de purificación abierto");
        }

        public void Hide()
        {
            if (window) window.gameObject.SetActive(false);
            if (purifier) purifier.Close();
            // El overlay raíz es una Image a pantalla completa: si queda activa bloquea todos los clics
            // del HUD y del mundo (IsPointerOverGameObject siempre true). Apagamos el modal completo.
            gameObject.SetActive(false);
        }

        private void OnBranch(int index)
        {
            if (!purifier) purifier = FindAnyObjectByType<WaterPurifierMinigame>();
            if (!purifier) return;
            bool ok = purifier.Purify((TechBranch)index);
            Debug.Log($"[HUD] Purificación {(ok ? "aplicada" : "rechazada")}: {BranchNames[index]} (contenedores={purifier.Containers})");
            Refresh();
        }

        private void Refresh()
        {
            if (!purifier) purifier = FindAnyObjectByType<WaterPurifierMinigame>();
            if (titleText) titleText.text = purifier ? purifier.StationName.ToUpperInvariant() : "ESTACIÓN DE PURIFICACIÓN";
            if (containersText) containersText.text = purifier ? $"Contenedores purificados: {purifier.Containers}/{purifier.MaxContainers}" : "Sin estación en la escena";
            if (hintText) hintText.text = "Cada contenedor sube un nivel de la rama elegida.";

            for (int i = 0; i < 3; i++)
            {
                if (!purifier) { UiKit.SetInteractableColors(branchButtons[i], false); continue; }
                int level = purifier.LevelOf((TechBranch)i);
                branchLevel[i].text = $"Nv {level}/3 · {BranchEffect[i]}";
                UiKit.SetInteractableColors(branchButtons[i], purifier.Containers > 0 && level < 3);
            }
        }
    }
}

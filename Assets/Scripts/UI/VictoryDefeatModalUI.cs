using System;
using UnityEngine;
using UnityEngine.UI;

namespace InterventionWars.UI
{
    /// <summary>
    /// GDD §05: modal de Victoria / Derrota. Lo abre el RTSHudManager cuando
    /// <see cref="InterventionWars.Objectives.MissionObjectiveManager"/> declara la misión cumplida.
    /// </summary>
    public class VictoryDefeatModalUI : MonoBehaviour
    {
        private RectTransform window;
        private Text titleText, subtitleText, statsText;
        private Button actionButton;
        private Text actionLabel;
        private Action action;

        public bool IsOpen => window && window.gameObject.activeSelf;

        private bool built;

        private void Awake() => Build();

        public static VictoryDefeatModalUI Create(Transform canvasRoot)
        {
            var go = new GameObject("VictoryDefeatModal", typeof(RectTransform));
            go.transform.SetParent(canvasRoot, false);
            var modal = go.AddComponent<VictoryDefeatModalUI>();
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
            overlay.color = new Color(0f, 0f, 0f, 0.7f);

            var winRT = UiKit.Anchor(transform, "Window", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(620f, 300f), new Color(0.06f, 0.09f, 0.13f, 0.98f));
            window = winRT;

            var titleRT = UiKit.Anchor(winRT, "Title", new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -28f), new Vector2(580f, 46f));
            titleText = UiKit.Label(titleRT, "VICTORIA", 34, UiKit.AccentColor, TextAnchor.MiddleCenter, FontStyle.Bold);

            var subRT = UiKit.Anchor(winRT, "Subtitle", new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -80f), new Vector2(560f, 26f));
            subtitleText = UiKit.Label(subRT, string.Empty, 17, UiKit.TextColor, TextAnchor.MiddleCenter);

            var statsRT = UiKit.Anchor(winRT, "Stats", new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -118f), new Vector2(560f, 60f));
            statsText = UiKit.Label(statsRT, string.Empty, 13, UiKit.NeutralColor, TextAnchor.UpperCenter);

            actionButton = UiKit.Button(winRT, "CONTINUAR", UiKit.PanelAccent, 16, out actionLabel);
            var btnRT = actionButton.GetComponent<RectTransform>();
            btnRT.anchorMin = btnRT.anchorMax = new Vector2(0.5f, 0f);
            btnRT.pivot = new Vector2(0.5f, 0f);
            btnRT.anchoredPosition = new Vector2(0f, 24f);
            btnRT.sizeDelta = new Vector2(220f, 44f);
            actionButton.onClick.AddListener(OnAction);

            Hide();
        }

        public void Show(bool victory, string title, string subtitle, string stats, string buttonLabel, Action onAction)
        {
            gameObject.SetActive(true);
            window.gameObject.SetActive(true);
            titleText.text = string.IsNullOrEmpty(title) ? (victory ? "VICTORIA" : "DERROTA") : title;
            titleText.color = victory ? UiKit.AccentColor : UiKit.DangerColor;
            subtitleText.text = subtitle ?? string.Empty;
            statsText.text = stats ?? string.Empty;
            actionLabel.text = string.IsNullOrEmpty(buttonLabel) ? "CONTINUAR" : buttonLabel;
            action = onAction;
            Debug.Log($"[HUD] Modal {(victory ? "de victoria" : "de derrota")}: {subtitleText.text}");
        }

        public void Hide()
        {
            if (window) window.gameObject.SetActive(false);
            // El overlay raíz es una Image a pantalla completa: si queda activa bloquea todos los clics
            // del HUD y del mundo (IsPointerOverGameObject siempre true). Apagamos el modal completo.
            gameObject.SetActive(false);
        }

        private void OnAction()
        {
            var cb = action;
            action = null;
            cb?.Invoke();
            Hide();
        }
    }
}

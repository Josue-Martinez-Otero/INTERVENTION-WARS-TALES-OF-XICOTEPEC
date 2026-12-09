using UnityEngine;
using UnityEngine.UI;

namespace InterventionWars.UI
{
    /// <summary>
    /// Utilidades de construcción de uGUI en runtime. El proyecto no usa TextMeshPro y el
    /// MapDebugPanel ya sigue esta convención (Canvas 1920×1080 + Text legacy).
    /// Las barras se escalan por anclas porque un Image sin sprite ignora fillAmount.
    /// </summary>
    public static class UiKit
    {
        public static Font DefaultFont => Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

        public static readonly Color PanelColor = new Color(0.055f, 0.075f, 0.11f, 0.92f);
        public static readonly Color PanelAccent = new Color(0.12f, 0.18f, 0.26f, 0.95f);
        public static readonly Color TextColor = new Color(0.88f, 0.93f, 1f, 1f);
        public static readonly Color AccentColor = new Color(1f, 0.82f, 0.35f, 1f);
        public static readonly Color SuppliedColor = new Color(0.45f, 0.85f, 1f, 1f);
        public static readonly Color EnergyColor = new Color(0.85f, 0.6f, 1f, 1f);
        public static readonly Color DangerColor = new Color(1f, 0.35f, 0.3f, 1f);
        public static readonly Color AllyColor = new Color(0.35f, 0.9f, 0.5f, 1f);
        public static readonly Color NeutralColor = new Color(0.55f, 0.6f, 0.68f, 1f);

        public static RectTransform Rect(Transform parent, string name)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            return go.GetComponent<RectTransform>();
        }

        public static RectTransform Stretch(Transform parent, string name, float left, float right, float bottom, float top, Color? color = null)
        {
            var rt = Rect(parent, name);
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = new Vector2(left, bottom);
            rt.offsetMax = new Vector2(-right, -top);
            if (color.HasValue)
            {
                var img = rt.gameObject.AddComponent<Image>();
                img.color = color.Value;
            }
            return rt;
        }

        public static RectTransform Anchor(Transform parent, string name, Vector2 anchor, Vector2 pivot, Vector2 position, Vector2 size, Color? color = null)
        {
            var rt = Rect(parent, name);
            rt.anchorMin = anchor;
            rt.anchorMax = anchor;
            rt.pivot = pivot;
            rt.anchoredPosition = position;
            rt.sizeDelta = size;
            if (color.HasValue)
            {
                var img = rt.gameObject.AddComponent<Image>();
                img.color = color.Value;
            }
            return rt;
        }

        public static Text Label(Transform parent, string text, int size, Color color, TextAnchor anchor = TextAnchor.MiddleLeft, FontStyle style = FontStyle.Normal)
        {
            var rt = Rect(parent, "Text");
            var t = rt.gameObject.AddComponent<Text>();
            t.text = text;
            t.font = DefaultFont;
            t.fontSize = size;
            t.color = color;
            t.alignment = anchor;
            t.fontStyle = style;
            t.horizontalOverflow = HorizontalWrapMode.Overflow;
            t.verticalOverflow = VerticalWrapMode.Overflow;
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
            return t;
        }

        /// <summary>Barra horizontal sin sprite: se rellena moviendo el ancla derecha.</summary>
        public static Image Bar(Transform parent, string name, Color color)
        {
            var rt = Rect(parent, name);
            var img = rt.gameObject.AddComponent<Image>();
            img.color = color;
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
            return img;
        }

        public static void SetBar(Image bar, float value)
        {
            if (!bar) return;
            var rt = bar.rectTransform;
            rt.anchorMin = new Vector2(0f, 0f);
            rt.anchorMax = new Vector2(Mathf.Clamp01(value), 1f);
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
        }

        public static Button Button(Transform parent, string label, Color color, int fontSize, out Text text)
        {
            var rt = Rect(parent, "Button");
            var img = rt.gameObject.AddComponent<Image>();
            img.color = color;
            var btn = rt.gameObject.AddComponent<Button>();
            btn.targetGraphic = img;

            var t = Label(rt, label, fontSize, Color.white, TextAnchor.MiddleCenter);
            t.horizontalOverflow = HorizontalWrapMode.Wrap;
            var trt = t.rectTransform;
            trt.offsetMin = new Vector2(4f, 2f);
            trt.offsetMax = new Vector2(-4f, -2f);
            text = t;
            return btn;
        }

        public static void SetInteractableColors(Button button, bool interactable)
        {
            if (!button) return;
            button.interactable = interactable;
            var img = button.GetComponent<Image>();
            if (img) img.color = interactable ? PanelAccent : new Color(0.16f, 0.16f, 0.18f, 0.9f);
        }
    }
}

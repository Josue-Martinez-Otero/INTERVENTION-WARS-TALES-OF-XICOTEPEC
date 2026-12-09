using UnityEngine;
using UnityEngine.UI;

namespace InterventionWars.UI
{
    /// <summary>
    /// Utilidades de construcción de uGUI en runtime. El proyecto no usa TextMeshPro y el
    /// MapDebugPanel ya sigue esta convención (Canvas 1920×1080 + Text legacy).
    /// Las barras se escalan por anclas porque un Image sin sprite ignora fillAmount.
    /// <para>
    /// Estilo Halo Wars: placas 9-slice con esquinas redondeadas y degradado vertical,
    /// sombra proyectada detrás de cada placa, filo de acento y botones con realce al pasar
    /// el cursor. Todo se genera en runtime (no hay sprites en el proyecto).
    /// </para>
    /// </summary>
    public static class UiKit
    {
        public static Font DefaultFont => Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

        // ------------------------------------------------------------------ PALETA
        public static readonly Color PanelColor = new Color(0.055f, 0.075f, 0.11f, 0.92f);
        public static readonly Color PanelGlass = new Color(0.07f, 0.105f, 0.155f, 0.88f);
        public static readonly Color PanelAccent = new Color(0.12f, 0.18f, 0.26f, 0.95f);
        public static readonly Color EdgeColor = new Color(0.32f, 0.56f, 0.80f, 0.55f);
        public static readonly Color TextColor = new Color(0.88f, 0.93f, 1f, 1f);
        public static readonly Color AccentColor = new Color(1f, 0.82f, 0.35f, 1f);
        public static readonly Color SuppliedColor = new Color(0.45f, 0.85f, 1f, 1f);
        public static readonly Color EnergyColor = new Color(0.85f, 0.6f, 1f, 1f);
        public static readonly Color DangerColor = new Color(1f, 0.35f, 0.3f, 1f);
        public static readonly Color AllyColor = new Color(0.35f, 0.9f, 0.5f, 1f);
        public static readonly Color NeutralColor = new Color(0.55f, 0.6f, 0.68f, 1f);

        private static Sprite panelSprite;

        /// <summary>Placa 9-slice (64×64, borde 20) con esquinas redondeadas y brillo superior.</summary>
        public static Sprite PanelSprite
        {
            get
            {
                if (!panelSprite) panelSprite = BuildPanelSprite();
                return panelSprite;
            }
        }

        // ------------------------------------------------------------- PRIMITIVAS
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

        // ----------------------------------------------------------------- PLACAS
        /// <summary>Placa redondeada con sombra: el contenedor estándar del HUD.</summary>
        public static RectTransform Plate(Transform parent, string name, Vector2 anchor, Vector2 pivot, Vector2 position, Vector2 size,
                                          Color? color = null, bool shadow = true, bool bordered = true)
        {
            var rt = Anchor(parent, name, anchor, pivot, position, size);
            Decorate(rt, color ?? PanelColor, shadow, bordered);
            return rt;
        }

        /// <summary>Convierte un RectTransform en placa 9-slice decorativa (no bloquea clics).</summary>
        public static void Decorate(RectTransform rt, Color color, bool shadow = true, bool bordered = true)
        {
            if (!rt) return;
            var img = rt.GetComponent<Image>();
            if (!img) img = rt.gameObject.AddComponent<Image>();
            img.sprite = PanelSprite;
            img.type = Image.Type.Sliced;
            img.pixelsPerUnitMultiplier = 1f;
            img.color = color;
            img.raycastTarget = false;

            if (shadow) AddShadow(rt);
            if (bordered) Edge(rt, EdgeColor, 1f);
        }

        /// <summary>Sombra suave detrás de la placa: un hermano del mismo tamaño, desplazado.</summary>
        public static void AddShadow(RectTransform rt, float alpha = 0.5f, float offsetY = -4f, float spread = 4f)
        {
            if (!rt || !rt.parent) return;

            var go = new GameObject("Shadow", typeof(RectTransform), typeof(Image));
            var srt = go.GetComponent<RectTransform>();
            srt.SetParent(rt.parent, false);
            srt.SetSiblingIndex(Mathf.Max(0, rt.GetSiblingIndex()));

            srt.anchorMin = rt.anchorMin;
            srt.anchorMax = rt.anchorMax;
            srt.pivot = rt.pivot;
            srt.anchoredPosition = rt.anchoredPosition + new Vector2(0f, offsetY);
            srt.sizeDelta = rt.sizeDelta + new Vector2(spread, spread);

            var img = go.GetComponent<Image>();
            img.sprite = PanelSprite;
            img.type = Image.Type.Sliced;
            img.color = new Color(0f, 0f, 0f, alpha);
            img.raycastTarget = false;
        }

        /// <summary>Filo interior de 1 px que separa la placa del fondo del juego.</summary>
        public static void Edge(RectTransform rt, Color color, float thickness = 1f)
        {
            if (!rt) return;
            var edge = Stretch(rt, "Edge", 0f, 0f, 0f, 0f);
            var img = edge.gameObject.AddComponent<Image>();
            img.sprite = PanelSprite;
            img.type = Image.Type.Sliced;
            img.color = color;
            img.raycastTarget = false;

            var outline = edge.gameObject.AddComponent<Outline>();
            outline.effectColor = color;
            outline.effectDistance = new Vector2(thickness, thickness);
            outline.useGraphicAlpha = false;

            // Se rellena sólo el contorno: el centro queda transparente.
            img.color = new Color(color.r, color.g, color.b, 0f);
        }

        /// <summary>Franja de acento (subrayado de cabecera).</summary>
        public static Image AccentStrip(Transform parent, string name, Color color, Vector2 anchor, Vector2 pivot, Vector2 position, Vector2 size)
        {
            var rt = Anchor(parent, name, anchor, pivot, position, size);
            var img = rt.gameObject.AddComponent<Image>();
            img.sprite = PanelSprite;
            img.type = Image.Type.Sliced;
            img.color = color;
            img.raycastTarget = false;
            return img;
        }

        // ----------------------------------------------------------------- TEXTO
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
            t.raycastTarget = false;
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;

            var shadow = rt.gameObject.AddComponent<Shadow>();
            shadow.effectColor = new Color(0f, 0f, 0f, 0.65f);
            shadow.effectDistance = new Vector2(1f, -1f);
            shadow.useGraphicAlpha = true;
            return t;
        }

        /// <summary>Etiqueta de cabecera con acento y contorno para que se lea sobre el terreno.</summary>
        public static Text Header(Transform parent, string text, int size = 13)
        {
            var t = Label(parent, text, size, AccentColor, TextAnchor.MiddleLeft, FontStyle.Bold);
            var outline = t.gameObject.AddComponent<Outline>();
            outline.effectColor = new Color(0f, 0f, 0f, 0.5f);
            outline.effectDistance = new Vector2(1f, -1f);
            return t;
        }

        /// <summary>Tecla dibujada como pastilla (Q/W/E/R, ESPACIO…).</summary>
        public static Text KeyCap(Transform parent, string key, Vector2 anchor, Vector2 pivot, Vector2 position, Vector2 size, Color? color = null)
        {
            var rt = Anchor(parent, $"Key_{key}", anchor, pivot, position, size);
            var img = rt.gameObject.AddComponent<Image>();
            img.sprite = PanelSprite;
            img.type = Image.Type.Sliced;
            img.color = color ?? new Color(0.16f, 0.22f, 0.30f, 0.95f);
            img.raycastTarget = false;

            var t = Label(rt, key, Mathf.RoundToInt(Mathf.Min(size.x, size.y) * 0.52f), TextColor, TextAnchor.MiddleCenter, FontStyle.Bold);
            return t;
        }

        // ----------------------------------------------------------------- BARRAS
        /// <summary>Barra horizontal sin sprite: se rellena moviendo el ancla derecha.</summary>
        public static Image Bar(Transform parent, string name, Color color)
        {
            var rt = Rect(parent, name);
            var img = rt.gameObject.AddComponent<Image>();
            img.color = color;
            img.raycastTarget = false;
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

        /// <summary>Barra con fondo oscuro, relleno y marco: el formato del HUD.</summary>
        public static Image Gauge(Transform parent, string name, Vector2 anchor, Vector2 pivot, Vector2 position, Vector2 size,
                                  Color fill, out Image background, out Text label, int fontSize = 10)
        {
            var back = Anchor(parent, name, anchor, pivot, position, size, new Color(0f, 0f, 0f, 0.62f));
            background = back.GetComponent<Image>();
            background.raycastTarget = false;

            var bar = Bar(back, "Fill", fill);
            SetBar(bar, 1f);

            var labelRT = Stretch(back, "Text", 5f, 5f, 0f, 0f);
            label = Label(labelRT, string.Empty, fontSize, new Color(1f, 1f, 1f, 0.92f), TextAnchor.MiddleLeft, FontStyle.Bold);
            return bar;
        }

        // ----------------------------------------------------------------- BOTONES
        public static Button Button(Transform parent, string label, Color color, int fontSize, out Text text)
        {
            var rt = Rect(parent, "Button");
            var img = rt.gameObject.AddComponent<Image>();
            img.sprite = PanelSprite;
            img.type = Image.Type.Sliced;
            img.color = color;
            img.raycastTarget = true;

            var btn = rt.gameObject.AddComponent<Button>();
            btn.targetGraphic = img;

            var colors = btn.colors;
            colors.normalColor = new Color(0.92f, 0.92f, 0.92f, 1f);
            colors.highlightedColor = Color.white;
            colors.pressedColor = new Color(0.72f, 0.72f, 0.72f, 1f);
            colors.selectedColor = Color.white;
            colors.disabledColor = new Color(0.55f, 0.55f, 0.55f, 0.55f);
            colors.fadeDuration = 0.08f;
            btn.colors = colors;

            var t = Label(rt, label, fontSize, Color.white, TextAnchor.MiddleCenter);
            t.horizontalOverflow = HorizontalWrapMode.Wrap;
            var trt = t.rectTransform;
            trt.offsetMin = new Vector2(6f, 3f);
            trt.offsetMax = new Vector2(-6f, -3f);
            text = t;
            return btn;
        }

        public static void SetInteractableColors(Button button, bool interactable)
        {
            if (!button) return;
            button.interactable = interactable;
            var img = button.GetComponent<Image>();
            if (img)
                img.color = interactable
                    ? new Color(PanelAccent.r + 0.06f, PanelAccent.g + 0.10f, PanelAccent.b + 0.14f, 1f)
                    : new Color(0.14f, 0.15f, 0.17f, 0.92f);
        }

        // ---------------------------------------------------------------- FÁBRICA
        private static Sprite BuildPanelSprite()
        {
            const int size = 64;
            const int radius = 14;
            const int border = 20;

            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = "UiKit_Panel",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
                hideFlags = HideFlags.DontSave
            };

            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                // Degradado vertical tenue: más claro arriba para simular luz cenital.
                byte value = (byte)Mathf.Lerp(226f, 255f, y / (float)(size - 1));
                for (int x = 0; x < size; x++)
                {
                    float inside = RoundedInside(x + 0.5f, y + 0.5f, size, radius);
                    byte alpha = (byte)(Mathf.Clamp01(inside + 0.5f) * 255f);
                    pixels[y * size + x] = new Color32(value, value, value, alpha);
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply(false, false);

            return Sprite.Create(tex, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f), 100f, 0,
                                 SpriteMeshType.FullRect, new Vector4(border, border, border, border));
        }

        /// <summary>Distancia positiva dentro del rectángulo redondeado (0 = borde).</summary>
        private static float RoundedInside(float x, float y, int size, float radius)
        {
            float cx = Mathf.Clamp(x, radius, size - radius);
            float cy = Mathf.Clamp(y, radius, size - radius);
            return radius - Vector2.Distance(new Vector2(x, y), new Vector2(cx, cy));
        }
    }
}

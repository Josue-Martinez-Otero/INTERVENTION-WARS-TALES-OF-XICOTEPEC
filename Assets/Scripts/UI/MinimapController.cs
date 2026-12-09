using System.Collections.Generic;
using InterventionWars.CameraControl;
using InterventionWars.DebugTools;
using InterventionWars.Objectives;
using InterventionWars.Units;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace InterventionWars.UI
{
    /// <summary>
    /// GDD §05.2: minimapa interactivo. Renderiza el terreno con una cámara cenital a
    /// RenderTexture, pinta indicadores (azul Coalición, rojo Ascendidos, amarillo objetivos)
    /// y al hacer clic/toque mueve la cámara RTS al punto pulsado.
    /// </summary>
    public class MinimapController : MonoBehaviour
    {
        [SerializeField] private float worldExtent = 360f;
        [SerializeField] private float cameraHeight = 500f;
        [SerializeField] private int textureSize = 256;
        [SerializeField] private float dotInterval = 0.2f;
        [SerializeField] private int maxDots = 48;
        [SerializeField] private Color coalitionColor = new Color(0.35f, 0.7f, 1f, 1f);
        [SerializeField] private Color ascendedColor = new Color(1f, 0.35f, 0.3f, 1f);
        [SerializeField] private Color objectiveColor = new Color(1f, 0.85f, 0.3f, 1f);

        public RawImage MinimapImage { get; private set; }
        public Camera MinimapCamera => minimapCamera;

        private RawImage image;
        private RectTransform dotsLayer;
        private Camera minimapCamera;
        private RenderTexture renderTexture;
        private readonly List<Image> dots = new List<Image>();
        private float nextDots;
        private RTSCameraController rtsCamera;

        public void Build(RectTransform parent)
        {
            MinimapImage = image = parent.gameObject.GetComponent<RawImage>();
            if (!image)
            {
                // Un GameObject sólo admite un Graphic: si hay un Image (p. ej. el fondo del frame),
                // hay que quitarlo antes de añadir el RawImage o AddComponent devuelve null.
                var conflicting = parent.gameObject.GetComponent<Graphic>();
                if (conflicting) DestroyImmediate(conflicting);
                image = parent.gameObject.AddComponent<RawImage>();
            }
            if (!image)
            {
                Debug.LogError("[Minimap] no se pudo crear el RawImage del minimapa");
                return;
            }

            renderTexture = new RenderTexture(textureSize, textureSize, 16, RenderTextureFormat.Default);
            renderTexture.name = "RT_Minimap";
            image.texture = renderTexture;
            image.color = Color.white;

            var camGO = new GameObject("MinimapCamera");
            camGO.transform.SetParent(transform.root, true);   // fuera del Canvas: sigue viva con el HUD oculto
            minimapCamera = camGO.AddComponent<Camera>();
            minimapCamera.orthographic = true;
            minimapCamera.orthographicSize = worldExtent;
            minimapCamera.cullingMask = ~(1 << 5);   // excluye la capa UI
            minimapCamera.targetTexture = renderTexture;
            minimapCamera.clearFlags = CameraClearFlags.SolidColor;
            minimapCamera.backgroundColor = new Color(0.05f, 0.07f, 0.06f, 1f);
            minimapCamera.nearClipPlane = 1f;
            minimapCamera.farClipPlane = 3000f;
            minimapCamera.depth = -20;
            minimapCamera.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
            // Render manual (cada 0,2 s y sin niebla): el render automático pintaba el mapa
            // blanquecino por la niebla exponencial y costaba un draw de todo el bosque por frame.
            minimapCamera.enabled = false;

            dotsLayer = UiKit.Rect(parent, "Dots");
            dotsLayer.anchorMin = Vector2.zero;
            dotsLayer.anchorMax = Vector2.one;
            dotsLayer.offsetMin = Vector2.zero;
            dotsLayer.offsetMax = Vector2.zero;

            var button = parent.gameObject.GetComponent<Button>();
            if (!button) button = parent.gameObject.AddComponent<Button>();
            button.transition = Selectable.Transition.None;
            button.onClick.AddListener(() => FocusOnPointer(Mouse.current != null ? Mouse.current.position.ReadValue() : Vector2.zero));
        }

        public void FocusOnPointer(Vector2 screenPoint)
        {
            if (!image) return;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(image.rectTransform, screenPoint, null, out Vector2 local)) return;
            var rect = image.rectTransform.rect;
            float u = Mathf.Clamp01((local.x - rect.x) / rect.width);
            float v = Mathf.Clamp01((local.y - rect.y) / rect.height);

            Vector3 center = MinimapCenter;
            Vector3 world = center + new Vector3((u - 0.5f) * 2f * worldExtent, 0f, (v - 0.5f) * 2f * worldExtent);
            FocusCameraOn(world);
        }

        private Vector3 MinimapCenter
        {
            get
            {
                if (!rtsCamera) rtsCamera = FindAnyObjectByType<RTSCameraController>();
                if (rtsCamera) return rtsCamera.Focus;
                var cam = Camera.main;
                return cam ? cam.transform.position : Vector3.zero;
            }
        }

        private void FocusCameraOn(Vector3 world)
        {
            if (!rtsCamera) rtsCamera = FindAnyObjectByType<RTSCameraController>();
            if (rtsCamera) { rtsCamera.FocusOn(world); Debug.Log($"[Minimap] Cámara RTS -> {world}"); return; }
            var cam = Camera.main;
            if (cam)
            {
                var focus = cam.GetComponent<RTSCameraFocusTarget>();
                if (focus) focus.FocusOn(world);
                else cam.transform.position = world + new Vector3(0f, 60f, -35f);
            }
        }

        private void LateUpdate()
        {
            if (!minimapCamera) return;
            Vector3 center = MinimapCenter;
            minimapCamera.transform.position = new Vector3(center.x, center.y + cameraHeight, center.z);

            if (Time.time >= nextDots)
            {
                nextDots = Time.time + Mathf.Max(0.05f, dotInterval);
                RefreshDots(center);
                RenderMinimap();
            }
        }

        /// <summary>Render manual del minimapa con la niebla apagada para que el terreno se lea.</summary>
        private void RenderMinimap()
        {
            if (!minimapCamera || !renderTexture) return;

            bool fogWasOn = RenderSettings.fog;
            RenderSettings.fog = false;
            minimapCamera.Render();
            RenderSettings.fog = fogWasOn;
        }

        private void RefreshDots(Vector3 center)
        {
            int used = 0;
            used = PlaceDots(used, center);

            for (int i = used; i < dots.Count; i++)
                if (dots[i] && dots[i].gameObject.activeSelf) dots[i].gameObject.SetActive(false);
        }

        private int PlaceDots(int used, Vector3 center)
        {
            foreach (var u in UnitStats.All)
            {
                if (!u || u.IsDead) continue;
                if (used >= maxDots) break;
                var color = u.Faction == Faction.Coalition ? coalitionColor : ascendedColor;
                PlaceDot(used++, center, u.transform.position, color, 5f);
            }

            foreach (var node in InhibitorCaptureNode.All)
            {
                if (used >= maxDots) break;
                if (!node || node.IsCaptured) continue;
                PlaceDot(used++, center, node.transform.position, objectiveColor, 7f);
            }
            return used;
        }

        private void PlaceDot(int index, Vector3 center, Vector3 world, Color color, float size)
        {
            while (dots.Count <= index)
            {
                var rt = UiKit.Rect(dotsLayer, "Dot");
                rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
                rt.pivot = new Vector2(0.5f, 0.5f);
                rt.sizeDelta = new Vector2(size, size);
                var img = rt.gameObject.AddComponent<Image>();
                img.raycastTarget = false;
                dots.Add(img);
            }

            var dot = dots[index];
            if (!dot) return;
            dot.color = color;
            dot.rectTransform.sizeDelta = new Vector2(size, size);
            if (!dot.gameObject.activeSelf) dot.gameObject.SetActive(true);

            var rect = image.rectTransform.rect;
            float nx = Mathf.Clamp((world.x - center.x) / (2f * worldExtent), -0.5f, 0.5f);
            float nz = Mathf.Clamp((world.z - center.z) / (2f * worldExtent), -0.5f, 0.5f);
            dot.rectTransform.anchoredPosition = new Vector2(nx * rect.width, nz * rect.height);
        }

        private void OnDestroy()
        {
            if (minimapCamera) minimapCamera.targetTexture = null;
            if (renderTexture) renderTexture.Release();
            if (renderTexture) Destroy(renderTexture);
        }
    }
}

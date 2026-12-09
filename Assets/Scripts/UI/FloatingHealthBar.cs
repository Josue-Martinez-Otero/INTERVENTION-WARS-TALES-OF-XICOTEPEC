using System;
using InterventionWars.Building;
using InterventionWars.DebugTools;
using InterventionWars.Objectives;
using UnityEngine;

namespace InterventionWars.UI
{
    /// <summary>
    /// GDD §02: barra de vida/progreso flotante sobre el mundo (estructuras en construcción,
    /// inhibidores en hackeo). Se autoengancha al componente que la acompaña o se enlaza
    /// por delegados con <see cref="SetProvider"/>.
    /// </summary>
    public class FloatingHealthBar : MonoBehaviour
    {
        [SerializeField] private float heightOffset = 3.2f;
        [SerializeField] private float width = 2.2f;
        [SerializeField] private float height = 0.22f;
        [SerializeField] private bool hideWhenFull = true;
        [SerializeField] private Color fullColor = new Color(0.3f, 0.95f, 0.45f, 0.95f);
        [SerializeField] private Color pendingColor = new Color(1f, 0.78f, 0.25f, 0.95f);
        [SerializeField] private Color progressColor = new Color(0.35f, 0.85f, 1f, 0.95f);

        private Func<float> provider;
        private Func<Color> colorProvider;
        private Transform root;
        private Transform fillQuad;
        private Camera cam;
        private Material backMaterial, fillMaterial;
        private Color currentColor;

        private BuildableStructure structure;
        private InhibitorCaptureNode inhibitor;

        private void Awake()
        {
            structure = GetComponent<BuildableStructure>() ?? GetComponentInParent<BuildableStructure>();
            inhibitor = GetComponent<InhibitorCaptureNode>() ?? GetComponentInParent<InhibitorCaptureNode>();

            if (structure)
            {
                provider = () => structure.IsOperational ? structure.HealthNormalized : structure.BuildProgress;
                colorProvider = () => structure.IsOperational ? fullColor : pendingColor;
            }
            else if (inhibitor)
            {
                provider = () => inhibitor.Progress;
                colorProvider = () => progressColor;
            }
        }

        public void SetProvider(Func<float> valueProvider, Color color, float worldHeight = 3.2f)
        {
            provider = valueProvider;
            colorProvider = () => color;
            heightOffset = worldHeight;
        }

        private void Start()
        {
            if (provider == null) { enabled = false; return; }
            BuildQuads();
            cam = Camera.main;
        }

        private void BuildQuads()
        {
            root = new GameObject("FloatingBar").transform;
            root.SetParent(transform, false);
            root.localPosition = Vector3.up * heightOffset;
            float scaleFix = transform.lossyScale.x > 0.0001f ? 1f / transform.lossyScale.x : 1f;
            root.localScale = Vector3.one * scaleFix;

            backMaterial = DebugVisuals.CreateTransparentMaterial(new Color(0f, 0f, 0f, 0.72f));
            currentColor = colorProvider != null ? colorProvider() : fullColor;
            fillMaterial = DebugVisuals.CreateTransparentMaterial(currentColor);

            CreateQuad("BG", backMaterial, width + 0.08f, height + 0.08f, 0.002f);
            fillQuad = CreateQuad("Fill", fillMaterial, width, height, 0f);
        }

        private Transform CreateQuad(string quadName, Material material, float w, float h, float z)
        {
            var q = GameObject.CreatePrimitive(PrimitiveType.Quad);
            q.name = quadName;
            var col = q.GetComponent<Collider>();
            if (col) Destroy(col);
            var r = q.GetComponent<Renderer>();
            r.sharedMaterial = material;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            q.transform.SetParent(root, false);
            q.transform.localPosition = new Vector3(0f, 0f, z);
            q.transform.localScale = new Vector3(w, h, 1f);
            return q.transform;
        }

        private void LateUpdate()
        {
            if (!root || provider == null) return;
            if (!cam) cam = Camera.main;

            float value = Mathf.Clamp01(provider());
            bool visible = !(hideWhenFull && value >= 0.999f && (structure == null || structure.IsOperational));
            if (root.gameObject.activeSelf != visible) root.gameObject.SetActive(visible);
            if (!visible) return;

            if (cam) root.rotation = Quaternion.LookRotation(root.position - cam.transform.position);

            var color = colorProvider != null ? colorProvider() : fullColor;
            if (fillMaterial && (color.r != currentColor.r || color.g != currentColor.g || color.b != currentColor.b))
            {
                currentColor = color;
                fillMaterial.color = color;
            }

            fillQuad.localScale = new Vector3(width * value, height, 1f);
            fillQuad.localPosition = new Vector3(-(width - width * value) * 0.5f, 0f, 0f);
        }
    }
}

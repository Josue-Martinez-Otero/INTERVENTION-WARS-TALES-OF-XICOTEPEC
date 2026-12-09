using InterventionWars.DebugTools;
using UnityEngine;

namespace InterventionWars.Units
{
    /// <summary>Barra de vida/escudo flotante ligera (quads unlit con billboard hacia la cámara).</summary>
    [RequireComponent(typeof(UnitStats))]
    public class HealthBar : MonoBehaviour
    {
        [SerializeField] private float heightOffset = 2.3f;
        [SerializeField] private float width = 1.4f;
        [SerializeField] private float height = 0.14f;
        [SerializeField] private Color allyColor = new Color(0.2f, 0.85f, 0.35f, 1f);
        [SerializeField] private Color enemyColor = new Color(0.9f, 0.2f, 0.2f, 1f);
        [SerializeField] private Color shieldColor = new Color(0.3f, 0.75f, 1f, 1f);

        private UnitStats stats;
        private Transform root, fill, shield;
        private Camera cam;

        public void SetHeightOffset(float h) { heightOffset = h; if (root) root.localPosition = Vector3.up * heightOffset; }

        private void Awake() => stats = GetComponent<UnitStats>();

        private void Start()
        {
            root = new GameObject("HealthBar").transform;
            root.SetParent(transform, false);
            root.localPosition = Vector3.up * heightOffset;
            var scaleFix = transform.lossyScale.x > 0.0001f ? 1f / transform.lossyScale.x : 1f;
            root.localScale = Vector3.one * scaleFix;

            CreateQuad("BG", new Color(0f, 0f, 0f, 0.7f), width + 0.06f, height + 0.06f, 0.002f);
            fill = CreateQuad("Fill", stats.Faction == Faction.Coalition ? allyColor : enemyColor, width, height, 0f);
            if (stats.MaxShield > 0f) shield = CreateQuad("Shield", shieldColor, width, height * 0.45f, -0.001f);
            cam = Camera.main;
        }

        private Transform CreateQuad(string n, Color c, float w, float h, float z)
        {
            var q = GameObject.CreatePrimitive(PrimitiveType.Quad);
            q.name = n;
            Destroy(q.GetComponent<Collider>());
            var r = q.GetComponent<Renderer>();
            r.sharedMaterial = DebugVisuals.CreateTransparentMaterial(c);
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            q.transform.SetParent(root, false);
            q.transform.localPosition = new Vector3(0f, 0f, z);
            q.transform.localScale = new Vector3(w, h, 1f);
            return q.transform;
        }

        private void LateUpdate()
        {
            if (!root) return;
            if (stats.IsDead) { root.gameObject.SetActive(false); return; }
            if (!cam) cam = Camera.main;
            if (cam) root.rotation = Quaternion.LookRotation(root.position - cam.transform.position);

            float hp = stats.MaxHealth > 0f ? Mathf.Clamp01(stats.CurrentHealth / stats.MaxHealth) : 0f;
            fill.localScale = new Vector3(width * hp, height, 1f);
            fill.localPosition = new Vector3(-(width - width * hp) * 0.5f, 0f, 0f);
            if (shield)
            {
                float sh = Mathf.Clamp01(stats.CurrentShield / Mathf.Max(1f, stats.MaxShield));
                shield.localScale = new Vector3(width * sh, height * 0.45f, 1f);
                shield.localPosition = new Vector3(-(width - width * sh) * 0.5f, height * 0.75f, -0.001f);
            }
        }
    }
}

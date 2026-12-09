using InterventionWars.DebugTools;
using InterventionWars.Units;
using UnityEngine;

namespace InterventionWars.Environment
{
    /// <summary>
    /// GDD §04: trigger en vegetación densa/barrancos. Las unidades de La Coalición que entran
    /// activan isHiddenInFog y reducen el radio de detección enemigo hasta disparar o salir.
    /// </summary>
    [RequireComponent(typeof(BoxCollider))]
    public class FogAndStealthZone : MonoBehaviour
    {
        [SerializeField, Range(0.05f, 1f)] private float detectionMultiplier = 0.35f;
        [SerializeField] private Color debugColor = new Color(0.4f, 0.6f, 0.9f, 0.25f);

        private GameObject runtimeVisual;

        private void Reset() => GetComponent<BoxCollider>().isTrigger = true;

        private void Awake()
        {
            var box = GetComponent<BoxCollider>();
            box.isTrigger = true;
            runtimeVisual = GameObject.CreatePrimitive(PrimitiveType.Cube);
            runtimeVisual.name = "StealthZoneVisual";
            Destroy(runtimeVisual.GetComponent<Collider>());
            runtimeVisual.transform.SetParent(transform, false);
            runtimeVisual.transform.localPosition = box.center;
            runtimeVisual.transform.localScale = box.size;
            runtimeVisual.GetComponent<Renderer>().sharedMaterial = DebugVisuals.CreateTransparentMaterial(debugColor);
            runtimeVisual.SetActive(DebugVisuals.ShowRanges);
        }

        private void OnEnable() => DebugVisuals.Changed += OnDebugChanged;
        private void OnDisable() => DebugVisuals.Changed -= OnDebugChanged;
        private void OnDebugChanged(bool show) { if (runtimeVisual) runtimeVisual.SetActive(show); }

        private void OnTriggerEnter(Collider other)
        {
            var unit = other.GetComponentInParent<UnitStats>();
            if (unit && unit.Faction == Faction.Coalition) unit.EnterFogZone(this, detectionMultiplier);
        }

        private void OnTriggerExit(Collider other)
        {
            var unit = other.GetComponentInParent<UnitStats>();
            if (unit) unit.ExitFogZone(this);
        }

        private void OnDrawGizmos()
        {
            var box = GetComponent<BoxCollider>();
            if (!box) return;
            Gizmos.matrix = transform.localToWorldMatrix;
            Gizmos.color = debugColor;
            Gizmos.DrawCube(box.center, box.size);
            Gizmos.color = new Color(debugColor.r, debugColor.g, debugColor.b, 1f);
            Gizmos.DrawWireCube(box.center, box.size);
        }
    }
}

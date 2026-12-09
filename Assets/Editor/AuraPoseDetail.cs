using System.Text;
using InterventionWars.Units;
using UnityEngine;

namespace InterventionWars.EditorTools
{
    /// <summary>Detalle de la postura: qué hueso se tomó para cada brazo y hacia dónde apunta.</summary>
    public static class AuraPoseDetail
    {
        public static void Execute()
        {
            var sb = new StringBuilder();
            int shown = 0;
            foreach (var stats in Object.FindObjectsByType<UnitStats>(FindObjectsSortMode.None))
            {
                if (shown >= 6) break;
                var anim = stats.GetComponentInChildren<Animator>(true);
                Transform visual = anim ? anim.transform : null;
                if (!visual) continue;
                shown++;

                sb.AppendLine($"== {stats.name} ({(stats.Definition ? stats.Definition.unitName : "?")})");
                foreach (var t in visual.GetComponentsInChildren<Transform>(true))
                {
                    string n = t.name.ToLowerInvariant();
                    if (n.Contains("twist")) continue;
                    bool left = n.Contains("leftarm") || n.Contains("l_upperarm");
                    bool right = n.Contains("rightarm") || n.Contains("r_upperarm");
                    if ((!left && !right) || n.Contains("forearm") || n.Contains("hand")) continue;

                    Vector3 c0 = t.childCount > 0 ? (t.GetChild(0).position - t.position) : Vector3.zero;
                    Vector3 c1 = t.childCount > 1 ? (t.GetChild(1).position - t.position) : Vector3.zero;
                    sb.AppendLine($"   {(left ? "IZQ" : "DER")} '{t.name}' hijos={t.childCount}");
                    if (c0 != Vector3.zero) sb.AppendLine($"      hijo0 '{t.GetChild(0).name}' anguloVsAbajo={Vector3.Angle(c0.normalized, Vector3.down):F0} len={c0.magnitude:F2}");
                    if (c1 != Vector3.zero) sb.AppendLine($"      hijo1 '{t.GetChild(1).name}' anguloVsAbajo={Vector3.Angle(c1.normalized, Vector3.down):F0} len={c1.magnitude:F2}");
                }
            }
            Debug.Log(sb.ToString());
        }
    }
}

using System.Text;
using InterventionWars.Units;
using UnityEngine;

namespace InterventionWars.EditorTools
{
    /// <summary>
    /// Sonda de Play Mode: comprueba que UnitIdlePose encuentra los huesos y que el brazo queda
    /// colgando (dirección cercana a "abajo") en vez de extendido (pose T), y resume las
    /// guarniciones de la trocha.
    /// </summary>
    public static class AuraPoseProbe
    {
        public static void Execute()
        {
            var sb = new StringBuilder();
            int total = 0, conPose = 0, brazosAbajo = 0;

            foreach (var stats in Object.FindObjectsByType<UnitStats>(FindObjectsSortMode.None))
            {
                total++;
                var pose = stats.GetComponent<UnitIdlePose>();
                if (!pose) { sb.AppendLine($"  {stats.name}: SIN UnitIdlePose"); continue; }
                conPose++;

                Transform visual = null;
                var anim = stats.GetComponentInChildren<Animator>(true);
                if (anim) visual = anim.transform;
                if (!visual) continue;

                float[] angles = new float[2];
                int found = 0;
                foreach (var t in visual.GetComponentsInChildren<Transform>(true))
                {
                    string n = t.name.ToLowerInvariant();
                    if (n.Contains("twist")) continue;
                    bool upper = (n.Contains("leftarm") || n.Contains("l_upperarm") || n.Contains("rightarm") || n.Contains("r_upperarm"))
                                 && !n.Contains("forearm");
                    if (!upper) continue;

                    Vector3 dir = t.childCount > 0 ? (t.GetChild(0).position - t.position).normalized : Vector3.zero;
                    if (dir == Vector3.zero) continue;
                    angles[found] = Vector3.Angle(dir, Vector3.down);
                    found++;
                    if (found >= 2) break;
                }

                string tag = found > 0 ? $"ángulos vs abajo = {angles[0]:F0}°{(found > 1 ? $" y {angles[1]:F0}°" : "")}" : "no encontré el hueso del brazo";
                bool ok = found > 0 && angles[0] < 45f;
                if (ok) brazosAbajo++;
                sb.AppendLine($"  {stats.name}: {tag} {(ok ? "OK brazos caídos" : "REVISAR")}");
            }

            sb.AppendLine($"  RESUMEN: unidades={total} conPose={conPose} brazosCaidos={brazosAbajo}");

            int ambushes = 0;
            var root = GameObject.Find("TacticalLayer/Squads/Enemies_Ascendidos/Trail_Ambushes");
            if (root)
            {
                ambushes = root.transform.childCount;
                sb.AppendLine($"  guarniciones de trocha: {ambushes} puestos");
                for (int i = 0; i < Mathf.Min(ambushes, 10); i++)
                {
                    var post = root.transform.GetChild(i);
                    sb.AppendLine($"    {post.name} en {post.position} con {post.childCount} unidades");
                }
            }
            else sb.AppendLine("  SIN grupo Trail_Ambushes");

            var apron = GameObject.Find("Horizon_Apron");
            sb.AppendLine($"  Horizon_Apron={(apron ? apron.transform.position.ToString() : "<none>")} niebla densidad={RenderSettings.fogDensity}");

            Debug.Log(sb.ToString());
        }
    }
}

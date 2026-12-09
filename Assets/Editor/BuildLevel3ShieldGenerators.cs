using System.Collections.Generic;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using InterventionWars.Environment;
using InterventionWars.Units;

/// <summary>
/// Coloca los 4 generadores de escudo de cresta del Nivel 3 (GDD §05) y el HighGroundModifier
/// de escena que UnitCombat busca en Start (si no existe, se crea uno "auto" en el origen).
/// Idempotente: borra los objetos que él mismo creó antes de volver a generarlos.
/// </summary>
public static class BuildLevel3ShieldGenerators
{
    const string ParentPath = "TacticalLayer/Bastion";
    const string Prefix = "Cresta_ShieldGenerator_";
    const float Radius = 55f;
    const float ShieldPerSecond = 30f;
    const float MesaClearance = 200f;      // no tapar la arena del jefe
    const float MesaMaxDistance = 750f;    // las crestas deben coronar el bastión, no el borde del mapa
    const float PointClearance = 70f;      // ni los puntos tácticos / spawns
    const float MinSeparation = 150f;      // crestas bien repartidas
    static readonly Vector2 MesaUv = new Vector2(0.8308f, 0.9147f);

    private struct Cand { public float cota; public Vector3 pos; }

    public static string Execute()
    {
        var log = new StringBuilder();
        var terrain = Terrain.activeTerrain;
        if (!terrain) return "[SHIELD] no hay Terrain activo";
        var data = terrain.terrainData;
        Vector3 o = terrain.transform.position;

        // --- idempotencia ---
        var parent = GameObject.Find(ParentPath);
        if (parent == null)
        {
            var tl = GameObject.Find("TacticalLayer");
            if (tl == null) return "[SHIELD] no existe TacticalLayer";
            var bastion = new GameObject("Bastion");
            bastion.transform.SetParent(tl.transform, false);
            parent = bastion;
        }
        for (int i = parent.transform.childCount - 1; i >= 0; i--)
        {
            var c = parent.transform.GetChild(i);
            if (c.name.StartsWith(Prefix)) Object.DestroyImmediate(c.gameObject);
        }

        // --- referencias a evitar ---
        Vector3 mesa = o + new Vector3(MesaUv.x * data.size.x, 0f, MesaUv.y * data.size.z);
        var avoid = new List<Vector3>();
        var points = GameObject.Find("TacticalLayer/Points");
        if (points != null)
            foreach (Transform c in points.transform) avoid.Add(c.position);

        // --- muestreo del terreno dentro del anillo que corona el bastión ---
        Vector3 center = o + new Vector3(data.size.x * 0.5f, 0f, data.size.z * 0.5f);
        int crestas = 4;
        var cands = new List<Cand>();

        int step = 2;   // cada 2 % del lado => 50x50 muestras
        for (int ix = 2; ix < 98; ix += step)
        {
            for (int iz = 2; iz < 98; iz += step)
            {
                float u = ix / 100f, v = iz / 100f;
                Vector3 p = o + new Vector3(u * data.size.x, 0f, v * data.size.z);
                p.y = o.y + data.GetInterpolatedHeight(u, v);
                float distMesa = Vector2.Distance(new Vector2(p.x, p.z), new Vector2(mesa.x, mesa.z));
                if (distMesa < MesaClearance || distMesa > MesaMaxDistance) continue;
                bool nearPoint = false;
                foreach (var a in avoid)
                    if (Vector2.Distance(new Vector2(p.x, p.z), new Vector2(a.x, a.z)) < PointClearance) { nearPoint = true; break; }
                if (nearPoint) continue;
                cands.Add(new Cand { cota = p.y, pos = p });
            }
        }

        // --- las N cotas más altas, separadas entre sí (la meseta está junto al borde del DEM,
        //     así que no siempre hay candidato en las cuatro orientaciones) ---
        var chosen = new List<Vector3>();
        cands.Sort((a, b) => b.cota.CompareTo(a.cota));
        foreach (var cand in cands)
        {
            if (chosen.Count >= crestas) break;
            bool tooClose = false;
            foreach (var c in chosen)
                if (Vector2.Distance(new Vector2(c.x, c.z), new Vector2(cand.pos.x, cand.pos.z)) < MinSeparation) { tooClose = true; break; }
            if (tooClose) continue;
            chosen.Add(cand.pos);
        }
        log.AppendLine($"[SHIELD] candidatos en el anillo={cands.Count}");

        // --- crear generadores ---
        for (int i = 0; i < chosen.Count; i++)
        {
            var go = new GameObject($"{Prefix}{i + 1:D2}");
            go.transform.SetParent(parent.transform, false);
            go.transform.position = chosen[i] + Vector3.up * 0.5f;
            var gen = go.AddComponent<ShieldGenerator>();
            gen.Configure($"Cresta {i + 1:D2}", Faction.Ascended, Radius, ShieldPerSecond);
            float cota = chosen[i].y;
            log.AppendLine($"[SHIELD] {go.name} en ({chosen[i].x:F1}, {cota:F1}, {chosen[i].z:F1}) cota={cota:F1} m " +
                           $"dist_meseta={Vector2.Distance(new Vector2(chosen[i].x, chosen[i].z), new Vector2(mesa.x, mesa.z)):F0} m");
        }

        // --- HighGroundModifier: las 17 unidades del nivel ya lo traen; no se crea uno de escena ---
        var hgs = Object.FindObjectsByType<HighGroundModifier>();
        log.AppendLine($"[SHIELD] HighGroundModifier en escena={hgs.Length} (deben ser uno por unidad)");

        var scene = EditorSceneManager.GetActiveScene();
        EditorSceneManager.MarkSceneDirty(scene);
        bool saved = EditorSceneManager.SaveScene(scene);
        log.AppendLine($"[SHIELD] generadores={chosen.Count} escena_guardada={saved}");
        return log.ToString();
    }
}

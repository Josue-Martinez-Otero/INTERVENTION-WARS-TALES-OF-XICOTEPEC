using System.Globalization;
using System.Text;
using Unity.AI.Navigation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;

// Cresta de la presa del Nivel 2 (estructura transitable).
//
// Medido sobre el heightmap: el vaso es una vaguada norte-sur con el fondo por debajo de la cota
// de agua (880 m). La cerrada natural esta en z ~ -186, donde el fondo baja a 877-880 m y las
// laderas suben a 900 m en x=660 y a 948 m en x=880.
//
// Se levanta un muro de presa que cierra esa cerrada: corona plana a 900 m (20 m sobre el agua),
// cara de aguas arriba casi vertical (no transitable), talud de aguas abajo suave que empalma con
// el fondo seco, y estribos que mueren en las dos laderas.
//
// REGLA: solo se sube terreno, nunca se baja (Mathf.Max). En la primera version un Lerp puro
// recorto 145 m de ladera al este porque alli el terreno natural ya supera la cota de corona.
//
// Se talla sobre el heightmap ACTUAL: depende de Level2TrailCut y debe ejecutarse despues de el.
public static class Level2DamCrest
{
    const double BaseElevM = 846.81305;

    const float CrestElevM = 900f;     // cota de la corona (20 m sobre el agua)
    const float CrestMinX = 645f;      // estribo oeste
    const float CrestMaxX = 815f;      // estribo este
    const float EndFade = 18f;         // el muro muere en las laderas

    const float ZSouthRamp = -226f;    // pie del talud de aguas abajo
    const float ZTopSouth = -192f;     // borde sur de la corona
    const float ZTopNorth = -180f;     // borde norte de la corona
    const float ZNorthFace = -172f;    // pie de la cara de aguas arriba

    const int RockLayer = 1;

    public static string Execute()
    {
        var log = new StringBuilder();
        var terrain = Terrain.activeTerrain;
        if (!terrain) return "no hay Terrain activo";
        var data = terrain.terrainData;

        Vector3 origin = terrain.transform.position;
        Vector3 size = data.size;
        int res = data.heightmapResolution;
        log.AppendLine($"terreno '{terrain.name}' size={size} res={res} paso X {size.x / (res - 1):F2} m / Z {size.z / (res - 1):F2} m");

        var heights = data.GetHeights(0, 0, res, res);
        float ElevAt(int x, int z) => (float)(BaseElevM + heights[z, x] * size.y);
        int XToIndex(float worldX) => Mathf.Clamp(Mathf.RoundToInt((worldX - origin.x) / size.x * (res - 1)), 0, res - 1);
        int ZToIndex(float worldZ) => Mathf.Clamp(Mathf.RoundToInt((worldZ - origin.z) / size.z * (res - 1)), 0, res - 1);

        log.AppendLine("--- cerrada antes del muro ---");
        foreach (var x in new[] { 645f, 700f, 760f, 815f })
            log.AppendLine($"  x={x,4:F0}  z=-186:{ElevAt(XToIndex(x), ZToIndex(-186f)),6:F0}  " +
                           $"z=-176:{ElevAt(XToIndex(x), ZToIndex(-176f)),6:F0}  " +
                           $"z=-226:{ElevAt(XToIndex(x), ZToIndex(-226f)),6:F0}");

        // ---------------------------------------------- 1. muro
        float targetNorm = (float)((CrestElevM - BaseElevM) / size.y);
        int ix0 = Mathf.Max(0, XToIndex(CrestMinX - EndFade));
        int ix1 = Mathf.Min(res - 1, XToIndex(CrestMaxX + EndFade));
        int iz0 = Mathf.Max(0, ZToIndex(ZSouthRamp));
        int iz1 = Mathf.Min(res - 1, ZToIndex(ZNorthFace));

        int raised = 0;
        float maxRaise = 0f, minDelta = 0f;

        for (int zi = iz0; zi <= iz1; zi++)
        {
            float wz = origin.z + zi / (float)(res - 1) * size.z;

            float wzWeight;
            if (wz >= ZTopSouth && wz <= ZTopNorth) wzWeight = 1f;
            else if (wz > ZSouthRamp && wz < ZTopSouth) wzWeight = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(ZSouthRamp, ZTopSouth, wz));
            else if (wz > ZTopNorth && wz < ZNorthFace) wzWeight = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(ZTopNorth, ZNorthFace, wz));
            else continue;

            for (int xi = ix0; xi <= ix1; xi++)
            {
                float wx = origin.x + xi / (float)(res - 1) * size.x;
                float wxWeight = Mathf.Min(
                    Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(CrestMinX - EndFade, CrestMinX, wx)),
                    1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(CrestMaxX, CrestMaxX + EndFade, wx)));

                float w = wxWeight * wzWeight;
                if (w <= 0.002f) continue;

                float before = heights[zi, xi];
                float filled = Mathf.Lerp(before, targetNorm, w);
                heights[zi, xi] = Mathf.Max(before, filled);   // nunca se recorta terreno
                float delta = (heights[zi, xi] - before) * size.y;
                if (delta > 0.05f) raised++;
                maxRaise = Mathf.Max(maxRaise, delta);
                minDelta = Mathf.Min(minDelta, delta);
            }
        }

        data.SetHeights(0, 0, heights);
        log.AppendLine($"muro: muestras realzadas={raised} realce max={maxRaise:F1} m, recorte min={minDelta:F2} m " +
                       $"(0 = no se toco nada a la baja)");
        log.AppendLine($"corona {CrestElevM:F0} m = {CrestElevM - 880f:F0} m sobre el agua; " +
                       $"X {CrestMinX:F0}..{CrestMaxX:F0} = {CrestMaxX - CrestMinX:F0} m de longitud, " +
                       $"cuerpo Z {ZSouthRamp:F0}..{ZNorthFace:F0} = {ZNorthFace - ZSouthRamp:F0} m");

        // ---------------------------------------------- 2. splat: regla por pendiente + corona en roca
        int ares = data.alphamapResolution;
        if (data.alphamapLayers > RockLayer)
        {
            var maps = new float[ares, ares, data.alphamapLayers];
            float rockPct = 0f;
            for (int y = 0; y < ares; y++)
                for (int x = 0; x < ares; x++)
                {
                    float slope = data.GetSteepness(x / (float)(ares - 1), y / (float)(ares - 1));
                    float rockW = Mathf.SmoothStep(0f, 1f, (slope - 20f) / 18f);
                    if (rockW > 0.5f) rockPct++;
                    maps[y, x, 0] = 1f - rockW;
                    maps[y, x, RockLayer] = rockW;
                }
            log.AppendLine($"splat reconstruido por pendiente: roca {rockPct * 100f / (ares * ares):F1}% del terreno");

            int ax0 = Mathf.Clamp(Mathf.RoundToInt((CrestMinX + 2f - origin.x) / size.x * ares), 0, ares - 1);
            int ax1 = Mathf.Clamp(Mathf.RoundToInt((CrestMaxX - 2f - origin.x) / size.x * ares), 0, ares - 1);
            int az0 = Mathf.Clamp(Mathf.RoundToInt((ZTopSouth + 1f - origin.z) / size.z * ares), 0, ares - 1);
            int az1 = Mathf.Clamp(Mathf.RoundToInt((ZTopNorth - 1f - origin.z) / size.z * ares), 0, ares - 1);
            int painted = 0;
            for (int z = az0; z <= az1; z++)
                for (int x = ax0; x <= ax1; x++)
                {
                    maps[z, x, 0] = 0f;
                    maps[z, x, RockLayer] = 1f;
                    painted++;
                }
            data.SetAlphamaps(0, 0, maps);
            log.AppendLine($"corona pintada de roca (capa {RockLayer}): {painted} texeles");
        }
        else log.AppendLine("aviso: el TerrainData no tiene capa de roca");

        EditorUtility.SetDirty(data);

        // ---------------------------------------------- 2b. volumen no caminable del vaso
        // La caja nacio con 90 m de alto centrada en la lamina de agua (y=33.19): su techo llegaba a
        // y=78 y envolvia la corona de la presa (y=53), marcandola No Caminable y cortando el NavMesh
        // justo en z=-208. Se baja a la franja -1..35, que cubre el vaso y su lamina pero ni la corona
        // (900 m) ni la trocha (886-891 m).
        var blocker = GameObject.Find("Volumen_NoCaminable_Agua");
        if (blocker)
        {
            var volume = blocker.GetComponent<Unity.AI.Navigation.NavMeshModifierVolume>();
            if (volume)
            {
                var so = new SerializedObject(volume);
                var sizeProp = so.FindProperty("m_Size");
                var centerProp = so.FindProperty("m_Center");
                if (sizeProp != null && centerProp != null)
                {
                    Vector3 oldSize = sizeProp.vector3Value;
                    sizeProp.vector3Value = new Vector3(oldSize.x, 36f, oldSize.z);
                    centerProp.vector3Value = new Vector3(centerProp.vector3Value.x, -16.19f, centerProp.vector3Value.z);
                    so.ApplyModifiedPropertiesWithoutUndo();
                    float halfY = sizeProp.vector3Value.y * 0.5f;
                    float worldCenterY = blocker.transform.position.y + centerProp.vector3Value.y;
                    log.AppendLine($"volumen del vaso ajustado: size {oldSize} -> {sizeProp.vector3Value}, " +
                                   $"franja en Y {worldCenterY - halfY:F1}..{worldCenterY + halfY:F1}");
                }
            }
        }

        // ---------------------------------------------- 3. rehornear y comprobar
        foreach (var s in Object.FindObjectsByType<NavMeshSurface>(FindObjectsSortMode.None))
        {
            s.BuildNavMesh();
            log.AppendLine("NavMesh rehorneado por [" + s.name + "]");
        }

        // Los sondeos van en Y de mundo: la cota en metros sobre el nivel del mar no es la Y del
        // terreno (el GameObject esta a y=0 y la cota base del DEM es 846.8 m).
        Vector3 V(float x, float z) => new Vector3(x, ElevAt(XToIndex(x), ZToIndex(z)) - (float)BaseElevM, z);
        log.AppendLine("--- comprobacion de transitabilidad ---");
        log.AppendLine($"  corona oeste  (655,-186): {NavSample(V(655f, -186f), 25f)}");
        log.AppendLine($"  corona centro (730,-186): {NavSample(V(730f, -186f), 25f)}");
        log.AppendLine($"  corona este   (805,-186): {NavSample(V(805f, -186f), 25f)}");
        log.AppendLine($"  pie del talud (730,-222): {NavSample(V(730f, -222f), 25f)}");
        log.AppendLine($"  agua al norte (730,-168): {NavSample(V(730f, -168f), 25f)}");
        log.AppendLine($"  fin de trocha (751,-249): {NavSample(V(751f, -249f), 25f)}");
        log.AppendLine($"  fondo del vaso (827,138): {NavSample(new Vector3(827f, 5.31f, 138f), 25f)}");
        log.AppendLine($"  vaso norte    (700,150): {NavSample(new Vector3(700f, 0f, 150f), 40f)}");

        if (NavMesh.SamplePosition(V(751f, -249f), out var from, 25f, NavMesh.AllAreas) &&
            NavMesh.SamplePosition(V(730f, -186f), out var to, 25f, NavMesh.AllAreas))
        {
            var path = new NavMeshPath();
            bool ok = NavMesh.CalculatePath(from.position, to.position, NavMesh.AllAreas, path);
            float len = 0f;
            for (int i = 1; i < path.corners.Length; i++) len += Vector3.Distance(path.corners[i - 1], path.corners[i]);
            log.AppendLine($"  subida a la corona desde la trocha: {path.status} {len:F0} m (recto {Vector3.Distance(from.position, to.position):F0} m)");
        }

        if (NavMesh.SamplePosition(V(660f, -186f), out var a, 25f, NavMesh.AllAreas) &&
            NavMesh.SamplePosition(V(805f, -186f), out var b, 25f, NavMesh.AllAreas))
        {
            var path = new NavMeshPath();
            bool ok = NavMesh.CalculatePath(a.position, b.position, NavMesh.AllAreas, path);
            float len = 0f;
            for (int i = 1; i < path.corners.Length; i++) len += Vector3.Distance(path.corners[i - 1], path.corners[i]);
            log.AppendLine($"  travesia de la corona: {path.status} {len:F0} m (recto {Vector3.Distance(a.position, b.position):F0} m)");
        }

        var scene = EditorSceneManager.GetActiveScene();
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        log.AppendLine("escena guardada");
        Debug.Log("[DAMCREST]\n" + log);
        return log.ToString();
    }

    static string NavSample(Vector3 probe, float radius)
    {
        if (!NavMesh.SamplePosition(probe, out NavMeshHit hit, radius, NavMesh.AllAreas)) return "SIN NAVMESH";
        return $"navmesh ({hit.position.x:F0}, {hit.position.y:F1}, {hit.position.z:F0}) desvio {hit.distance:F1} m";
    }
}

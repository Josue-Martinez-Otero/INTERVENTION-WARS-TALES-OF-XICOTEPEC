using System.Collections.Generic;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// PARTE 3 del Nivel 3: vegetacion del Cerro de la Ceiba.
//
// La ventana real sube de 893 a 1501 m, asi que la cobertura se reparte por cota: oyamel
// (bosque de altura) por encima de 1250 m, pino entre 1050 y 1400 m, sub-bosque en las
// laderas bajas y roca al descubierto en las pendientes fuertes. Se dejan limpios el camino
// (16 m a cada lado) y la meseta del bastion (75 m) para no tapar la arena del jefe.
//
// Idempotente: parte de cero instancias en cada pasada.
public static class BuildLevel3Vegetation
{
    const string PinePrefabPath = "Assets/Prefabs/Environment/Tree_Pine.prefab";
    const string OyamelPrefabPath = "Assets/Prefabs/Environment/Tree_Oyamel.prefab";
    const string BushPrefabPath = "Assets/Prefabs/Environment/Bush_Understory.prefab";
    const string RockPrefabPath = "Assets/Prefabs/Environment/Rock_Outcrop.prefab";

    // Densidad objetivo: la misma que el bosque de niebla del Nivel 1 (8816 arboles sobre
    // 1.02 km2 = 8.6 por 1000 m2). La ventana del Cerro de la Ceiba mide 1798 x 2334 m
    // (4.20 km2), asi que hacen falta ~35 500 instancias para que lea como bosque cerrado.
    const int PineCount = 13000, OyamelCount = 17500, BushCount = 3500, RockCount = 1500;
    const float BaseElev = 893.53f;
    const float TrailClear = 16f;        // radio limpio a los lados del camino
    const float MesaClear = 75f;         // la arena del jefe queda despejada
    static readonly Vector2 MesaUv = new Vector2(0.8308f, 0.9147f);   // igual que Level3Bastion

    public static string Execute()
    {
        var log = new StringBuilder();
        var terrain = Terrain.activeTerrain;
        if (!terrain) return "no hay Terrain activo";
        var data = terrain.terrainData;

        var pinePrefab = AssetDatabase.LoadAssetAtPath<GameObject>(PinePrefabPath);
        var oyamelPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(OyamelPrefabPath);
        var bushPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(BushPrefabPath);
        var rockPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(RockPrefabPath);
        if (!pinePrefab || !oyamelPrefab || !bushPrefab || !rockPrefab)
            return "faltan prefabs de vegetacion en Assets/Prefabs/Environment";

        int pine = EnsureTreePrototype(data, pinePrefab, 0.35f);
        int oyamel = EnsureTreePrototype(data, oyamelPrefab, 0.28f);
        int bush = EnsureTreePrototype(data, bushPrefab, 0.12f);
        int rock = EnsureTreePrototype(data, rockPrefab, 0.02f);
        log.AppendLine($"prototipos: pine=#{pine} oyamel=#{oyamel} bush=#{bush} rock=#{rock} total={data.treePrototypes.Length}");

        // --- traza del camino en metros locales, para despejarla ---
        var trail = new Vector2[Level3Bastion.TrailRoute.Length];
        for (int i = 0; i < trail.Length; i++)
            trail[i] = new Vector2(Level3Bastion.TrailRoute[i].x * data.size.x,
                                   Level3Bastion.TrailRoute[i].y * data.size.z);
        var mesaM = new Vector2(MesaUv.x * data.size.x, MesaUv.y * data.size.z);

        float DistToTrail(Vector2 p)
        {
            float best = float.MaxValue;
            for (int i = 1; i < trail.Length; i++)
            {
                Vector2 a = trail[i - 1], b = trail[i], ab = b - a;
                float len2 = ab.sqrMagnitude;
                float t = len2 < 1e-4f ? 0f : Mathf.Clamp01(Vector2.Dot(p - a, ab) / len2);
                best = Mathf.Min(best, Vector2.Distance(p, a + ab * t));
            }
            return best;
        }

        // --- idempotente: partimos de cero ---
        int before = data.treeInstanceCount;
        data.SetTreeInstances(new TreeInstance[0], true);

        var instances = new List<TreeInstance>(PineCount + OyamelCount + BushCount + RockCount);
        var rnd = new System.Random(3113);
        int p = 0, o = 0, b = 0, r = 0, attempts = 0;
        int skipTrail = 0, skipMesa = 0, skipSlope = 0, skipAltitude = 0;
        var need = new List<int>(4);

        while (attempts < 4000000)
        {
            attempts++;
            need.Clear();
            if (o < OyamelCount) need.Add(oyamel);
            if (p < PineCount) need.Add(pine);
            if (b < BushCount) need.Add(bush);
            if (r < RockCount) need.Add(rock);
            if (need.Count == 0) break;
            int proto = need[rnd.Next(need.Count)];

            float nx = 0.02f + (float)rnd.NextDouble() * 0.96f;
            float nz = 0.02f + (float)rnd.NextDouble() * 0.96f;

            var local = new Vector2(nx * data.size.x, nz * data.size.z);
            if (DistToTrail(local) < TrailClear) { skipTrail++; continue; }
            if (Vector2.Distance(local, mesaM) < MesaClear) { skipMesa++; continue; }

            float cota = BaseElev + data.GetInterpolatedHeight(nx, nz);
            // OJO: TerrainData.GetSteepness devuelve GRADOS (medido en este terreno: media 19.2,
            // max 56.9, frente a 19.4 grados reales por diferencias finitas), no un 0..1 normalizado.
            float steep = data.GetSteepness(nx, nz);

            // --- puertas de pendiente por tipo, en grados ---
            if (proto == rock && steep < 16f) { skipSlope++; continue; }        // roca solo en laderas
            if ((proto == pine || proto == oyamel) && steep > 56f) { skipSlope++; continue; }
            if (proto == bush && steep > 50f) { skipSlope++; continue; }

            // --- preferencia de cota (no descarte duro) ---
            double roll = rnd.NextDouble();
            if (proto == oyamel && cota < 1150f && roll > 0.30) { skipAltitude++; continue; }
            if (proto == pine && (cota < 1050f || cota > 1400f) && roll > 0.40) { skipAltitude++; continue; }
            if (proto == bush && cota > 1300f && roll > 0.25) { skipAltitude++; continue; }

            instances.Add(new TreeInstance
            {
                position = new Vector3(nx, 0f, nz),
                prototypeIndex = proto,
                widthScale = 0.75f + (float)rnd.NextDouble() * 0.7f,
                heightScale = 0.75f + (float)rnd.NextDouble() * 0.85f,
                rotation = (float)rnd.NextDouble() * Mathf.PI * 2f,
                color = Color.white,
                lightmapColor = Color.white
            });
            if (proto == pine) p++;
            else if (proto == oyamel) o++;
            else if (proto == bush) b++;
            else r++;
        }

        data.SetTreeInstances(instances.ToArray(), true);
        log.AppendLine($"instancias: {before} -> {instances.Count} (pino={p}, oyamel={o}, sub-bosque={b}, rocas={r})");
        log.AppendLine($"descartes: camino={skipTrail}, meseta={skipMesa}, pendiente={skipSlope}, cota={skipAltitude}, intentos={attempts}");

        // Distancias de dibujado propias del Nivel 3: con 35 500 arboles, 700/2500 m dejaban la
        // vista de la trocha en 22-24 fps (86 fps con los arboles apagados). A 450/1600 m la
        // densidad cercana no cambia y el coste cae al rango del Nivel 1.
        terrain.drawInstanced = true;
        terrain.treeBillboardDistance = 450f;
        terrain.treeMaximumFullLODCount = 500;
        terrain.treeCrossFadeLength = 40f;
        terrain.treeDistance = 1600f;
        log.AppendLine($"rendimiento: drawInstanced={terrain.drawInstanced} billboardDist={terrain.treeBillboardDistance:F0} treeDistance={terrain.treeDistance:F0}");

        EditorUtility.SetDirty(data);
        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        EditorSceneManager.SaveScene(EditorSceneManager.GetActiveScene());
        log.AppendLine("escena guardada (NavMesh sin rehornear: los arboles del terreno no son geometria de malla)");
        return log.ToString();
    }

    static int EnsureTreePrototype(TerrainData data, GameObject prefab, float bendFactor)
    {
        var protos = new List<TreePrototype>(data.treePrototypes);
        for (int i = 0; i < protos.Count; i++)
            if (protos[i].prefab == prefab) return i;
        protos.Add(new TreePrototype { prefab = prefab, bendFactor = bendFactor });
        data.treePrototypes = protos.ToArray();
        return protos.Count - 1;
    }
}

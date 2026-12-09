using System.Collections.Generic;
using System.Linq;
using InterventionWars.Building;
using InterventionWars.DebugTools;
using InterventionWars.Economy;
using InterventionWars.Environment;
using InterventionWars.Objectives;
using InterventionWars.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;

namespace InterventionWars.EditorTools
{
    /// <summary>
    /// Instala la rama de economía en los tres niveles: EconomyRoot (recursos, construcción,
    /// misión, HUD y panel F2), base inicial, objetivos de cada nivel y sus marcadores.
    /// Idempotente: borra lo que generó antes de volver a crearlo.
    /// Menú: Tools ▸ Intervention Wars ▸ Economía ▸ 2 · Montar escenas.
    /// </summary>
    public static class WireEconomyScenes
    {
        private static readonly string[] LevelScenes =
        {
            "Assets/Scenes/Level1_FogForest.unity",
            "Assets/Scenes/Level2_HydroDam.unity",
            "Assets/Scenes/Level3_CrestBastion.unity",
        };

        [MenuItem("Tools/Intervention Wars/Economia/2 - Montar escenas", priority = 11)]
        public static void Run()
        {
            string original = SceneManager.GetActiveScene().path;
            var report = new List<string>();

            foreach (string scenePath in LevelScenes)
            {
                if (!System.IO.File.Exists(scenePath))
                {
                    report.Add($"{scenePath}: NO EXISTE");
                    continue;
                }

                var scene = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);

                // Guarda de integridad: si la escena no abrió con contenido (asset corrupto o
                // carga fallida), NO se guarda nada, para no escribir una escena vacía encima.
                int rootCount = scene.GetRootGameObjects().Length;
                if (rootCount == 0 || Terrain.activeTerrain == null)
                {
                    report.Add($"{scene.name}: ABORTADO - la escena abrió vacía (roots={rootCount}, terreno={(Terrain.activeTerrain ? "OK" : "NULL")}); no se guardó");
                    Debug.LogError($"[EconomyScenes] {scene.name} abrió vacía: se aborta el montaje sin guardar.");
                    continue;
                }

                var root = BuildEconomyRoot();
                var structuresRoot = EnsureChild(root.transform, "Structures");

                int built = 0;
                built += PlaceCommandCenter(structuresRoot.transform);
                built += BuildLevelObjectives(scene.name);

                EditorSceneManager.MarkSceneDirty(scene);
                EditorSceneManager.SaveScene(scene);
                report.Add($"{scene.name}: EconomyRoot OK, {built} elementos de nivel");
                Debug.Log($"[EconomyScenes] {scene.name} montada ({built} elementos de nivel)");
            }

            if (!string.IsNullOrEmpty(original)) EditorSceneManager.OpenScene(original, OpenSceneMode.Single);
            AssetDatabase.SaveAssets();
            Debug.Log("[EconomyScenes] Reporte:\n  " + string.Join("\n  ", report));
        }

        // ------------------------------------------------------------- ROOT
        private static GameObject BuildEconomyRoot()
        {
            var existing = GameObject.Find("EconomyRoot");
            if (existing) Object.DestroyImmediate(existing);

            var root = new GameObject("EconomyRoot");

            var resources = root.AddComponent<ResourceManager>();
            var so = new SerializedObject(resources);
            so.FindProperty("startSupplies").floatValue = 700f;
            so.FindProperty("startEnergy").floatValue = 350f;
            so.FindProperty("populationCap").intValue = 60;
            so.ApplyModifiedPropertiesWithoutUndo();

            root.AddComponent<MissionObjectiveManager>();
            root.AddComponent<RTSHudManager>();
            root.AddComponent<EconomyDebugPanel>();

            var building = root.AddComponent<BuildingSystem>();
            var bso = new SerializedObject(building);
            var catalog = bso.FindProperty("catalog");
            var prefabs = BuildEconomyPrefabs.StructurePrefabs
                .Select(AssetDatabase.LoadAssetAtPath<GameObject>)
                .Where(p => p != null)
                .ToArray();
            catalog.arraySize = prefabs.Length;
            for (int i = 0; i < prefabs.Length; i++)
                catalog.GetArrayElementAtIndex(i).objectReferenceValue = prefabs[i];
            bso.FindProperty("requireCommandCenterRadius").boolValue = true;
            bso.FindProperty("logEvents").boolValue = true;
            bso.ApplyModifiedPropertiesWithoutUndo();

            return root;
        }

        // ------------------------------------------------------------ BASE INICIAL
        private static int PlaceCommandCenter(Transform structuresRoot)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>($"{BuildEconomyPrefabs.BuildingsFolder}/CommandCenter.prefab");
            if (!prefab) { Debug.LogWarning("[EconomyScenes] Falta CommandCenter.prefab"); return 0; }

            Vector3 point = FindTacticalPoint(new[] { "TP_BaseAliada", "TP_MesetaBastion", "TP_CimaCeiba", "TP_" });
            var instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab, structuresRoot);
            instance.name = "Base_CommandCenter";
            instance.transform.position = point + new Vector3(0f, 0f, 0f);
            instance.transform.rotation = Quaternion.identity;
            return 1;
        }

        // ------------------------------------------------------------ OBJETIVOS
        private static int BuildLevelObjectives(string sceneName)
        {
            if (sceneName.Contains("Level1")) return BuildInhibitors();
            if (sceneName.Contains("Level2")) return BuildPurification();
            if (sceneName.Contains("Level3")) return BuildGravitonShield();
            return 0;
        }

        private static int BuildInhibitors()
        {
            var parent = EnsureChild(null, "Objectives");
            int count = 0;

            var inhibitorPoints = FindTacticalPoints(new[] { "Inhibidor" });
            if (inhibitorPoints.Count < 3)
            {
                var fallback = FindTacticalPoints(new[] { "SpawnAscendidos", "Falda", "Trocha", "Meseta", "Cima", "TP_" });
                inhibitorPoints.AddRange(fallback);
            }

            for (int i = 0; i < inhibitorPoints.Count && count < 3; i++)
            {
                var existing = GameObject.Find($"Inhibidor_Plasma_{count + 1:00}");
                if (existing) Object.DestroyImmediate(existing);

                var go = CreateInhibitorVisual($"Inhibidor_Plasma_{count + 1:00}", inhibitorPoints[i], parent.transform);
                var node = go.AddComponent<InhibitorCaptureNode>();
                var so = new SerializedObject(node);
                so.FindProperty("inhibitorName").stringValue = $"Inhibidor de Plasma {count + 1}";
                so.ApplyModifiedPropertiesWithoutUndo();
                go.AddComponent<FloatingHealthBar>();
                count++;
            }

            Debug.Log($"[EconomyScenes] Nivel 1: {count} inhibidores de plasma creados");
            return count;
        }

        private static int BuildPurification()
        {
            var parent = EnsureChild(null, "Objectives");
            int created = 1;

            var existingStation = GameObject.Find("EstacionPurificacion");
            if (existingStation) Object.DestroyImmediate(existingStation);

            Vector3 stationPoint = FindTacticalPoint(new[] { "TP_BaseAliada", "TP_Presa", "TP_" });
            stationPoint += new Vector3(14f, 0f, 0f);
            stationPoint.y = SampleGround(stationPoint).y;

            var station = new GameObject("EstacionPurificacion");
            station.transform.SetParent(parent.transform, true);
            station.transform.position = stationPoint;
            AddSimplePart(station, "Tank", new Vector3(0f, 1.6f, 0f), new Vector3(5f, 3.2f, 5f), new Color(0.25f, 0.55f, 0.7f, 1f));
            AddSimplePart(station, "Pipe", new Vector3(0f, 3.4f, 0f), new Vector3(1f, 1.6f, 1f), new Color(0.8f, 0.6f, 0.25f, 1f));
            var purifier = station.AddComponent<WaterPurifierMinigame>();
            var pso = new SerializedObject(purifier);
            pso.FindProperty("stationName").stringValue = "Estación de Purificación (Presa Necaxa)";
            pso.ApplyModifiedPropertiesWithoutUndo();

            // Contenedores de plasma flotantes alrededor de la estación
            for (int i = 0; i < 6; i++)
            {
                var name = $"Contenedor_Plasma_{i + 1:00}";
                var old = GameObject.Find(name);
                if (old) Object.DestroyImmediate(old);

                float angle = i * Mathf.PI * 2f / 6f;
                Vector3 p = stationPoint + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * 26f;
                p.y = SampleGround(p).y + 1.4f;

                var crate = GameObject.CreatePrimitive(PrimitiveType.Cube);
                crate.name = name;
                crate.transform.SetParent(parent.transform, true);
                crate.transform.position = p;
                crate.transform.localScale = new Vector3(1.6f, 1.6f, 1.6f);
                crate.transform.rotation = Quaternion.Euler(0f, i * 37f, 0f);
                ApplyTransparentColor(crate, new Color(0.55f, 0.3f, 1f, 0.8f));

                var node = crate.AddComponent<ResourceNode>();
                var nso = new SerializedObject(node);
                nso.FindProperty("nodeName").stringValue = $"Contenedor de plasma {i + 1}";
                nso.FindProperty("type").enumValueIndex = (i % 2 == 0 ? (int)ResourceType.Supplies : (int)ResourceType.Energy);
                nso.FindProperty("amount").floatValue = 120f;
                nso.FindProperty("harvestRadius").floatValue = 10f;
                nso.FindProperty("ratePerSecond").floatValue = 25f;
                nso.ApplyModifiedPropertiesWithoutUndo();
                created++;
            }

            Debug.Log($"[EconomyScenes] Nivel 2: estación de purificación + 6 contenedores creados");
            return created;
        }

        private static int BuildGravitonShield()
        {
            var existing = GameObject.Find("CupulaGravitones");
            if (existing) Object.DestroyImmediate(existing);

            var crests = Object.FindObjectsByType<ShieldGenerator>()
                .Where(g => g.name.Contains("Cresta") || g.GeneratorName.Contains("Cresta"))
                .OrderBy(g => g.name)
                .ToList();
            if (crests.Count == 0)
                crests = Object.FindObjectsByType<ShieldGenerator>().OrderBy(g => g.name).ToList();

            Vector3 center = FindTacticalPoint(new[] { "TP_MesetaBastion", "TP_FaldaBastion", "TP_CimaCeiba", "TP_" });
            if (crests.Count > 0)
            {
                Vector3 sum = Vector3.zero;
                foreach (var c in crests) sum += c.transform.position;
                center = sum / crests.Count;
                // La cúpula se ancla a la fortaleza, no al promedio de las crestas.
                Vector3 fortress = FindTacticalPoint(new[] { "TP_MesetaBastion", "TP_FaldaBastion", "TP_" });
                if ((fortress - center).magnitude < 800f) center = fortress;
            }

            var go = new GameObject("CupulaGravitones");
            go.transform.position = new Vector3(center.x, center.y + 10f, center.z);
            var controller = go.AddComponent<GravitonShieldController>();
            var so = new SerializedObject(controller);
            var list = so.FindProperty("generators");
            list.arraySize = crests.Count;
            for (int i = 0; i < crests.Count; i++)
                list.GetArrayElementAtIndex(i).objectReferenceValue = crests[i];
            so.FindProperty("domeRadius").floatValue = 200f;
            so.ApplyModifiedPropertiesWithoutUndo();

            Debug.Log($"[EconomyScenes] Nivel 3: cúpula de gravitones con {crests.Count} generadores de cresta");
            return 1 + crests.Count;
        }

        // ------------------------------------------------------------- HELPERS
        private static GameObject CreateInhibitorVisual(string name, Vector3 position, Transform parent)
        {
            var root = new GameObject(name);
            root.transform.SetParent(parent, true);
            root.transform.position = new Vector3(position.x, SampleGround(position).y, position.z);

            AddSimplePart(root, "Base", new Vector3(0f, 0.6f, 0f), new Vector3(3.4f, 1.2f, 3.4f), new Color(0.22f, 0.26f, 0.32f, 1f));
            AddSimplePart(root, "Column", new Vector3(0f, 3.2f, 0f), new Vector3(1.4f, 5.2f, 1.4f), new Color(0.3f, 0.36f, 0.44f, 1f));
            AddSimplePart(root, "Core", new Vector3(0f, 6.2f, 0f), new Vector3(2.2f, 2.2f, 2.2f), new Color(0.35f, 0.85f, 1f, 1f));
            return root;
        }

        private static void AddSimplePart(GameObject parent, string partName, Vector3 localPos, Vector3 localScale, Color color)
        {
            var part = GameObject.CreatePrimitive(PrimitiveType.Cube);
            part.name = partName;
            part.transform.SetParent(parent.transform, false);
            part.transform.localPosition = localPos;
            part.transform.localScale = localScale;
            ApplyMaterialColor(part, color);
        }

        private static void ApplyMaterialColor(GameObject go, Color color)
        {
            var renderer = go.GetComponent<Renderer>();
            if (!renderer) return;
            var material = new Material(Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard")) { name = "M_GeneratedPart" };
            if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", color);
            material.color = color;
            renderer.sharedMaterial = material;
        }

        private static void ApplyTransparentColor(GameObject go, Color color)
        {
            var renderer = go.GetComponent<Renderer>();
            if (!renderer) return;
            renderer.sharedMaterial = DebugVisuals.CreateTransparentMaterial(color);
        }

        private static Vector3 FindTacticalPoint(string[] patterns)
        {
            var points = FindTacticalPoints(patterns);
            if (points.Count > 0) return points[0];
            var terrain = Terrain.activeTerrain;
            if (terrain)
            {
                Vector3 p = terrain.transform.position + terrain.terrainData.size * 0.5f;
                p.y = terrain.SampleHeight(p) + terrain.transform.position.y;
                return p;
            }
            return Vector3.zero;
        }

        private static List<Vector3> FindTacticalPoints(string[] patterns)
        {
            var result = new List<Vector3>();
            var transforms = Object.FindObjectsByType<Transform>();
            foreach (string pattern in patterns)
            {
                foreach (var t in transforms)
                {
                    if (!t || !t.name.StartsWith("TP_")) continue;
                    if (pattern != "TP_" && t.name.IndexOf(pattern, System.StringComparison.OrdinalIgnoreCase) < 0) continue;
                    if (result.Any(v => (v - t.position).sqrMagnitude < 4f)) continue;
                    result.Add(t.position);
                }
                if (result.Count >= 3) break;
            }
            return result;
        }

        private static Vector3 SampleGround(Vector3 position)
        {
            var terrain = Terrain.activeTerrain;
            if (!terrain) return position;
            float y = terrain.SampleHeight(position) + terrain.transform.position.y;
            return new Vector3(position.x, y, position.z);
        }

        private static GameObject EnsureChild(Transform parent, string name)
        {
            var existing = GameObject.Find(name);
            if (existing && parent == null) return existing;

            var go = new GameObject(name);
            if (parent) go.transform.SetParent(parent, false);
            return go;
        }
    }
}

using InterventionWars.Building;
using InterventionWars.Units;
using InterventionWars.UI;
using UnityEditor;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.UI;

namespace InterventionWars.EditorTools
{
    /// <summary>
    /// Genera el catálogo de estructuras de La Coalición (GDD §03) y los prefabs de UI (§05).
    /// Idempotente: vuelve a escribir los mismos assets sin duplicar nada.
    /// Menú: Tools ▸ Intervention Wars ▸ Economía ▸ 1 · Construir prefabs.
    /// </summary>
    public static class BuildEconomyPrefabs
    {
        public const string BuildingsFolder = "Assets/Prefabs/Buildings";
        public const string UiFolder = "Assets/UI/Prefabs";
        public const string MaterialsFolder = "Assets/Materials/Economy";

        public static readonly string[] StructurePrefabs =
        {
            $"{BuildingsFolder}/CommandCenter.prefab",
            $"{BuildingsFolder}/Barracks.prefab",
            $"{BuildingsFolder}/VehicleFactory.prefab",
            $"{BuildingsFolder}/AutoTurret.prefab",
            $"{BuildingsFolder}/AegisWall.prefab",
            $"{BuildingsFolder}/MedStation.prefab",
        };

        private const string AllyInfantry = "Assets/Prefabs/Allies/Ally_DonRamiro.prefab";
        private const string AllyMedic = "Assets/Prefabs/Allies/Ally_DraSofia.prefab";
        private const string MechaMamut = "Assets/Prefabs/Heroes/Hero_ValeriaCerbero.prefab";

        private static Material hull, trim, glass, white, barrier;

        [MenuItem("Tools/Intervention Wars/Economia/1 - Construir prefabs", priority = 10)]
        public static void Run()
        {
            EnsureFolder("Assets/Prefabs");
            EnsureFolder(BuildingsFolder);
            EnsureFolder("Assets/UI");
            EnsureFolder(UiFolder);
            EnsureFolder("Assets/Materials");
            EnsureFolder(MaterialsFolder);

            hull = CreateMaterial("M_Coalition_Hull", new Color(0.20f, 0.26f, 0.34f), 0.65f, 0.45f);
            trim = CreateMaterial("M_Coalition_Trim", new Color(0.85f, 0.48f, 0.12f), 0.35f, 0.55f);
            glass = CreateMaterial("M_Coalition_Glass", new Color(0.25f, 0.85f, 1f), 0.1f, 0.9f);
            white = CreateMaterial("M_Med_White", new Color(0.92f, 0.94f, 0.96f), 0.1f, 0.6f);
            barrier = CreateMaterial("M_Wall_Aegis", new Color(0.55f, 0.68f, 0.8f), 0.8f, 0.5f);

            BuildCommandCenter();
            BuildBarracks();
            BuildVehicleFactory();
            BuildAutoTurret();
            BuildAegisWall();
            BuildMedStation();
            BuildUiPrefabs();

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log($"[EconomyBuilder] Prefabs de estructuras y UI generados en {BuildingsFolder} y {UiFolder}");
        }

        // ------------------------------------------------------------- ESTRUCTURAS
        private static void BuildCommandCenter()
        {
            var root = NewStructureRoot("CommandCenter", StructureKind.CommandCenter, "Centro de Mando Móvil",
                new Vector2(0f, 0f), 12f, 2000f, 55f, true);

            AddBox(root, "Base", new Vector3(0f, 2f, 0f), new Vector3(12f, 4f, 12f), hull);
            AddBox(root, "Deck", new Vector3(0f, 4.6f, 0f), new Vector3(9f, 1f, 9f), trim);
            AddBox(root, "Tower", new Vector3(0f, 7.6f, 0f), new Vector3(5f, 5f, 5f), hull);
            AddCylinder(root, "Antenna", new Vector3(0f, 11f, 0f), new Vector3(0.25f, 3f, 0.25f), trim);
            for (int i = 0; i < 4; i++)
            {
                float x = (i % 2 == 0 ? -1f : 1f) * 4.6f;
                float z = (i < 2 ? -1f : 1f) * 4.6f;
                AddCylinder(root, $"Pylon_{i}", new Vector3(x, 2f, z), new Vector3(0.6f, 4f, 0.6f), glass);
            }
            AddObstacle(root, new Vector3(12f, 10f, 12f), new Vector3(0f, 5f, 0f));
            FinalizePrefab(root, $"{BuildingsFolder}/CommandCenter.prefab");
        }

        private static void BuildBarracks()
        {
            var root = NewStructureRoot("Barracks", StructureKind.Barracks, "Barracones de Infantería",
                new Vector2(150f, 25f), 10f, 900f, 0f, false);

            AddBox(root, "Body", new Vector3(0f, 2f, 0f), new Vector3(9f, 4f, 8f), hull);
            AddBox(root, "Roof", new Vector3(0f, 4.4f, 0f), new Vector3(9.6f, 0.8f, 8.6f), trim);
            AddBox(root, "Door", new Vector3(0f, 1.5f, -4.05f), new Vector3(2.4f, 3f, 0.3f), glass);
            AddBox(root, "Crate_L", new Vector3(-5.4f, 0.7f, -2.4f), new Vector3(1.4f, 1.4f, 1.4f), trim);
            AddBox(root, "Crate_R", new Vector3(5.4f, 0.7f, 2.4f), new Vector3(1.4f, 1.4f, 1.4f), trim);
            AddObstacle(root, new Vector3(9f, 5f, 8f), new Vector3(0f, 2.5f, 0f));

            var queue = root.AddComponent<UnitProductionQueue>();
            ConfigureQueue(queue, new[]
            {
                new EntrySpec("Escuadrón de Infantería", AllyInfantry, new Vector2(60f, 10f), 8f, 1),
                new EntrySpec("Médica de Campo", AllyMedic, new Vector2(90f, 30f), 10f, 1),
            });

            FinalizePrefab(root, $"{BuildingsFolder}/Barracks.prefab");
        }

        private static void BuildVehicleFactory()
        {
            var root = NewStructureRoot("VehicleFactory", StructureKind.VehicleFactory, "Taller de Blindados y Mechas",
                new Vector2(250f, 120f), 15f, 1200f, 0f, false);

            AddBox(root, "Body", new Vector3(0f, 2.5f, 0f), new Vector3(12f, 5f, 10f), hull);
            AddBox(root, "Roof", new Vector3(0f, 5.3f, 0f), new Vector3(12.6f, 0.6f, 10.6f), trim);
            AddBox(root, "BayLeft", new Vector3(-3f, 2f, -5.05f), new Vector3(3.6f, 3.4f, 0.3f), glass);
            AddBox(root, "BayRight", new Vector3(3f, 2f, -5.05f), new Vector3(3.6f, 3.4f, 0.3f), glass);
            var ramp = AddBox(root, "Ramp", new Vector3(0f, 0.5f, -7.4f), new Vector3(4.4f, 0.4f, 5f), trim);
            ramp.transform.localRotation = Quaternion.Euler(-12f, 0f, 0f);
            AddObstacle(root, new Vector3(12f, 6f, 10f), new Vector3(0f, 3f, 0f));

            var queue = root.AddComponent<UnitProductionQueue>();
            ConfigureQueue(queue, new[]
            {
                new EntrySpec("Mecha Titán Mamut (Valeria)", MechaMamut, new Vector2(300f, 150f), 18f, 3),
            });

            FinalizePrefab(root, $"{BuildingsFolder}/VehicleFactory.prefab");
        }

        private static void BuildAutoTurret()
        {
            var root = NewStructureRoot("AutoTurret", StructureKind.Turret, "Torreta Balística Automática",
                new Vector2(100f, 40f), 8f, 450f, 0f, false);

            AddCylinder(root, "Base", new Vector3(0f, 0.6f, 0f), new Vector3(2.4f, 0.6f, 2.4f), hull);
            AddCylinder(root, "Pillar", new Vector3(0f, 1.8f, 0f), new Vector3(0.8f, 1.2f, 0.8f), trim);

            var head = new GameObject("Head");
            head.transform.SetParent(root.transform, false);
            head.transform.localPosition = new Vector3(0f, 3.2f, 0f);
            AddBox(head, "Housing", Vector3.zero, new Vector3(2f, 1.4f, 2.4f), trim);
            var barrel = AddCylinder(head, "Barrel", new Vector3(0f, 0f, -1.9f), new Vector3(0.25f, 1.6f, 0.25f), hull);
            barrel.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);

            AddObstacle(root, new Vector3(3f, 4f, 3f), new Vector3(0f, 2f, 0f));

            var turret = root.AddComponent<TurretController>();
            var so = new SerializedObject(turret);
            so.FindProperty("hostileFaction").enumValueIndex = (int)Faction.Ascended;
            so.FindProperty("range").floatValue = 30f;
            so.FindProperty("damage").floatValue = 24f;
            so.FindProperty("fireInterval").floatValue = 1.1f;
            so.FindProperty("head").objectReferenceValue = head.transform;
            so.ApplyModifiedPropertiesWithoutUndo();

            FinalizePrefab(root, $"{BuildingsFolder}/AutoTurret.prefab");
        }

        private static void BuildAegisWall()
        {
            var root = NewStructureRoot("AegisWall", StructureKind.Wall, "Muro Aegis",
                new Vector2(60f, 30f), 5f, 700f, 0f, false);

            AddBox(root, "Wall", new Vector3(0f, 1.6f, 0f), new Vector3(8f, 3f, 0.8f), barrier);
            for (int i = -1; i <= 1; i++)
                AddCylinder(root, $"Pillar_{i + 1}", new Vector3(i * 3.6f, 1.8f, 0f), new Vector3(0.5f, 1.8f, 0.5f), trim);
            AddObstacle(root, new Vector3(8f, 3.2f, 1.2f), new Vector3(0f, 1.6f, 0f));

            FinalizePrefab(root, $"{BuildingsFolder}/AegisWall.prefab");
        }

        private static void BuildMedStation()
        {
            var root = NewStructureRoot("MedStation", StructureKind.MedStation, "Estación Médica / Reparación",
                new Vector2(120f, 60f), 8f, 500f, 0f, false, healPerSecond: 6f, healRadius: 14f);

            AddBox(root, "Body", new Vector3(0f, 1.5f, 0f), new Vector3(6f, 3f, 6f), white);
            AddBox(root, "Roof", new Vector3(0f, 3.2f, 0f), new Vector3(6.6f, 0.5f, 6.6f), trim);
            AddBox(root, "CrossV", new Vector3(0f, 1.9f, -3.1f), new Vector3(0.8f, 2f, 0.3f), glass);
            AddBox(root, "CrossH", new Vector3(0f, 1.9f, -3.1f), new Vector3(2f, 0.8f, 0.3f), glass);
            AddObstacle(root, new Vector3(6f, 4f, 6f), new Vector3(0f, 2f, 0f));

            FinalizePrefab(root, $"{BuildingsFolder}/MedStation.prefab");
        }

        // ---------------------------------------------------------------- UI PREFS
        private static void BuildUiPrefabs()
        {
            var hud = new GameObject("HUD_Canvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster), typeof(RTSHudManager));
            var canvas = hud.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 100;
            var scaler = hud.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;
            PrefabUtility.SaveAsPrefabAsset(hud, $"{UiFolder}/HUD_Canvas.prefab");
            Object.DestroyImmediate(hud);

            var purification = new GameObject("PurificationModal", typeof(RectTransform), typeof(PurificationModalUI));
            PrefabUtility.SaveAsPrefabAsset(purification, $"{UiFolder}/PurificationModal.prefab");
            Object.DestroyImmediate(purification);

            var victory = new GameObject("VictoryDefeatModal", typeof(RectTransform), typeof(VictoryDefeatModalUI));
            PrefabUtility.SaveAsPrefabAsset(victory, $"{UiFolder}/VictoryDefeatModal.prefab");
            Object.DestroyImmediate(victory);
        }

        // ----------------------------------------------------------------- HELPERS
        private struct EntrySpec
        {
            public readonly string name;
            public readonly string prefabPath;
            public readonly Vector2 cost;
            public readonly float seconds;
            public readonly int population;

            public EntrySpec(string name, string prefabPath, Vector2 cost, float seconds, int population)
            {
                this.name = name;
                this.prefabPath = prefabPath;
                this.cost = cost;
                this.seconds = seconds;
                this.population = population;
            }
        }

        private static void ConfigureQueue(UnitProductionQueue queue, EntrySpec[] specs)
        {
            var so = new SerializedObject(queue);
            var entries = so.FindProperty("entries");
            entries.arraySize = specs.Length;
            for (int i = 0; i < specs.Length; i++)
            {
                var element = entries.GetArrayElementAtIndex(i);
                var spec = specs[i];
                element.FindPropertyRelative("displayName").stringValue = spec.name;
                element.FindPropertyRelative("prefab").objectReferenceValue = AssetDatabase.LoadAssetAtPath<GameObject>(spec.prefabPath);
                element.FindPropertyRelative("cost.supplies").floatValue = spec.cost.x;
                element.FindPropertyRelative("cost.energy").floatValue = spec.cost.y;
                element.FindPropertyRelative("seconds").floatValue = spec.seconds;
                element.FindPropertyRelative("population").intValue = spec.population;

                if (!element.FindPropertyRelative("prefab").objectReferenceValue)
                    Debug.LogWarning($"[EconomyBuilder] Falta el prefab '{spec.prefabPath}' para la entrada '{spec.name}'");
            }
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static GameObject NewStructureRoot(string objectName, StructureKind kind, string displayName,
            Vector2 cost, float buildTime, float maxHealth, float buildRadius, bool deployed,
            float healPerSecond = 0f, float healRadius = 10f)
        {
            var root = new GameObject(objectName);
            var structure = root.AddComponent<BuildableStructure>();
            var so = new SerializedObject(structure);
            so.FindProperty("displayName").stringValue = displayName;
            so.FindProperty("kind").enumValueIndex = (int)kind;
            so.FindProperty("cost.supplies").floatValue = cost.x;
            so.FindProperty("cost.energy").floatValue = cost.y;
            so.FindProperty("buildTime").floatValue = buildTime;
            so.FindProperty("maxHealth").floatValue = maxHealth;
            so.FindProperty("buildRadius").floatValue = buildRadius;
            so.FindProperty("deployedOnStart").boolValue = deployed;
            so.FindProperty("healPerSecond").floatValue = healPerSecond;
            so.FindProperty("healRadius").floatValue = healRadius;
            so.ApplyModifiedPropertiesWithoutUndo();

            root.AddComponent<FloatingHealthBar>();
            return root;
        }

        private static NavMeshObstacle AddObstacle(GameObject root, Vector3 size, Vector3 center)
        {
            var obstacle = root.AddComponent<NavMeshObstacle>();
            obstacle.shape = NavMeshObstacleShape.Box;
            obstacle.size = size;
            obstacle.center = center;
            obstacle.carving = true;
            obstacle.carveOnlyStationary = true;
            return obstacle;
        }

        private static GameObject AddBox(GameObject parent, string partName, Vector3 localPos, Vector3 localScale, Material material)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = partName;
            go.transform.SetParent(parent.transform, false);
            go.transform.localPosition = localPos;
            go.transform.localScale = localScale;
            ApplyMaterial(go, material);
            return go;
        }

        private static GameObject AddCylinder(GameObject parent, string partName, Vector3 localPos, Vector3 localScale, Material material)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            go.name = partName;
            go.transform.SetParent(parent.transform, false);
            go.transform.localPosition = localPos;
            go.transform.localScale = localScale;
            ApplyMaterial(go, material);
            return go;
        }

        private static GameObject AddBox(Transform parent, string partName, Vector3 localPos, Vector3 localScale, Material material)
            => AddBox(parent.gameObject, partName, localPos, localScale, material);

        private static void ApplyMaterial(GameObject go, Material material)
        {
            var renderer = go.GetComponent<Renderer>();
            if (renderer && material) renderer.sharedMaterial = material;
        }

        private static void FinalizePrefab(GameObject root, string path)
        {
            PrefabUtility.SaveAsPrefabAsset(root, path);
            Object.DestroyImmediate(root);
        }

        private static Material CreateMaterial(string materialName, Color color, float metallic, float smoothness)
        {
            string path = $"{MaterialsFolder}/{materialName}.mat";
            var existing = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (existing) return existing;

            var shader = Shader.Find("Universal Render Pipeline/Lit");
            if (!shader) shader = Shader.Find("Standard");
            var material = new Material(shader) { name = materialName };
            if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", color);
            material.color = color;
            if (material.HasProperty("_Metallic")) material.SetFloat("_Metallic", metallic);
            if (material.HasProperty("_Smoothness")) material.SetFloat("_Smoothness", smoothness);
            if (material.HasProperty("_Glossiness")) material.SetFloat("_Glossiness", smoothness);
            AssetDatabase.CreateAsset(material, path);
            return material;
        }

        private static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = System.IO.Path.GetDirectoryName(path)?.Replace('\\', '/');
            string leaf = System.IO.Path.GetFileName(path);
            if (!string.IsNullOrEmpty(parent) && !AssetDatabase.IsValidFolder(parent)) EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, leaf);
        }
    }
}

using System.Collections.Generic;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.AI;
using InterventionWars.Units;
using InterventionWars.Environment;

public static class BuildUnitPrefabs
{
    class Spec
    {
        public string defName;      // asset en Assets/Data/Units
        public string prefabName;   // nombre del prefab
        public string tag;          // Hero | Ally | Enemy
        public string folder;       // Prefabs/Heroes | Allies | Enemies
        public string modelPath;    // ruta del modelo ("" si es el FBX de Mateo)
        public bool mateo;          // usa el FBX de Mateo
        public string avatarPath;   // avatar humanoide ("" si es el de Mateo)
        public string controller;   // AC_Hero | AC_Enemy
        public string weaponPath;   // ruta del arma ("" si no lleva)
        public float weaponLength;
        public string weaponAxis;   // X | Y | Z eje largo del arma
    }

    static readonly List<Spec> Specs = new List<Spec>
    {
        new Spec { defName = "UD_MateoGris", prefabName = "Hero_MateoGris", tag = "Hero", folder = "Prefabs/Heroes", mateo = true,
            modelPath = "Assets/Models/Characters/MateoGris/mateo_captain_gris_mendoza_20261107_180434/Meshy_AI_mateo_captain_gris_mendoza_20261102_character_mixamo.fbx",
            controller = "Assets/Animations/Characters/AC_Hero.controller",
            weaponPath = "Assets/Models/Weapons/Rifle_C14/Rifle_C14.fbx", weaponLength = 0.95f, weaponAxis = "Z" },

        new Spec { defName = "UD_ValeriaCerbero", prefabName = "Hero_ValeriaCerbero", tag = "Hero", folder = "Prefabs/Heroes",
            modelPath = "Assets/Models/Characters/ValeriaCerbero/ValeriaCerbero.glb", avatarPath = "Assets/Models/Characters/ValeriaCerbero/ValeriaCerbero_Avatar.asset",
            controller = "Assets/Animations/Characters/AC_Hero.controller",
            weaponPath = "Assets/Models/Weapons/Cannon_ARC8/Cannon_ARC8.fbx", weaponLength = 1.10f, weaponAxis = "X" },

        new Spec { defName = "UD_DiegoGaleon", prefabName = "Hero_DiegoGaleon", tag = "Hero", folder = "Prefabs/Heroes",
            modelPath = "Assets/Models/Characters/DiegoGaleon/DiegoGaleon.glb", avatarPath = "Assets/Models/Characters/DiegoGaleon/DiegoGaleon_Avatar.asset",
            controller = "Assets/Animations/Characters/AC_Hero.controller",
            weaponPath = "Assets/Models/Weapons/SMG_Sombra/SMG_Sombra.fbx", weaponLength = 0.70f, weaponAxis = "X" },

        new Spec { defName = "UD_DonRamiro", prefabName = "Ally_DonRamiro", tag = "Ally", folder = "Prefabs/Allies",
            modelPath = "Assets/Models/Characters/DonRamiro/DonRamiro.glb", avatarPath = "Assets/Models/Characters/DonRamiro/DonRamiro_Avatar.asset",
            controller = "Assets/Animations/Characters/AC_Hero.controller",
            weaponPath = "Assets/Models/Weapons/BoltRifle_Machete/BoltRifle_Machete.fbx", weaponLength = 1.10f, weaponAxis = "Z" },

        new Spec { defName = "UD_DraSofia", prefabName = "Ally_DraSofia", tag = "Ally", folder = "Prefabs/Allies",
            modelPath = "Assets/Models/Characters/DraSofia/DraSofia.glb", avatarPath = "Assets/Models/Characters/DraSofia/DraSofia_Avatar.asset",
            controller = "Assets/Animations/Characters/AC_Hero.controller",
            weaponPath = "Assets/Models/Weapons/Pistol_9mm/Pistol_9mm.fbx", weaponLength = 0.25f, weaponAxis = "Z" },

        new Spec { defName = "UD_DronChispas", prefabName = "Ally_DronChispas", tag = "Ally", folder = "Prefabs/Allies",
            modelPath = "Assets/Models/Characters/DronChispas/DronChispas.fbx", avatarPath = "", controller = "",
            weaponPath = "", weaponLength = 0f, weaponAxis = "" },

        new Spec { defName = "UD_SkeletonSoldier", prefabName = "Enemy_SkeletonSoldier", tag = "Enemy", folder = "Prefabs/Enemies",
            modelPath = "Assets/Models/Characters/SkeletonSoldier/SkeletonSoldier.glb", avatarPath = "Assets/Models/Characters/SkeletonSoldier/SkeletonSoldier_Avatar.asset",
            controller = "Assets/Animations/Enemies/AC_Enemy.controller",
            weaponPath = "Assets/Models/Weapons/PlasmaCarbine/PlasmaCarbine.fbx", weaponLength = 0.90f, weaponAxis = "X" },

        new Spec { defName = "UD_BlazonGuardian", prefabName = "Enemy_BlazonGuardian", tag = "Enemy", folder = "Prefabs/Enemies",
            modelPath = "Assets/Models/Characters/BlazonGuardian/BlazonGuardian.glb", avatarPath = "Assets/Models/Characters/BlazonGuardian/BlazonGuardian_Avatar.asset",
            controller = "Assets/Animations/Enemies/AC_Enemy.controller",
            weaponPath = "Assets/Models/Weapons/Staff_Destructor/Staff_Destructor.fbx", weaponLength = 2.00f, weaponAxis = "Y" },

        new Spec { defName = "UD_AscendedPraetorian", prefabName = "Enemy_AscendedPraetorian", tag = "Enemy", folder = "Prefabs/Enemies",
            modelPath = "Assets/Models/Characters/AscendedPraetorian/AscendedPraetorian.glb", avatarPath = "Assets/Models/Characters/AscendedPraetorian/AscendedPraetorian_Avatar.asset",
            controller = "Assets/Animations/Enemies/AC_Enemy.controller",
            weaponPath = "Assets/Models/Weapons/AntimatterCannon/AntimatterCannon.fbx", weaponLength = 1.20f, weaponAxis = "X" }
    };

    static void EnsureFolder(string path)
    {
        if (AssetDatabase.IsValidFolder(path)) return;
        var parts = path.Split('/');
        string cur = parts[0];
        for (int i = 1; i < parts.Length; i++)
        {
            if (!AssetDatabase.IsValidFolder(cur + "/" + parts[i])) AssetDatabase.CreateFolder(cur, parts[i]);
            cur += "/" + parts[i];
        }
    }

    static Transform FindBone(Transform root, params string[] names)
    {
        foreach (var t in root.GetComponentsInChildren<Transform>(true))
            foreach (var n in names)
                if (t.name.Equals(n, System.StringComparison.OrdinalIgnoreCase)) return t;
        foreach (var t in root.GetComponentsInChildren<Transform>(true))
            foreach (var n in names)
                if (t.name.EndsWith(n, System.StringComparison.OrdinalIgnoreCase)) return t;
        return null;
    }

    static Bounds RenderBounds(GameObject go)
    {
        var rs = go.GetComponentsInChildren<Renderer>();
        if (rs.Length == 0) return new Bounds(Vector3.zero, Vector3.one);
        var b = rs[0].bounds;
        for (int i = 1; i < rs.Length; i++) b.Encapsulate(rs[i].bounds);
        return b;
    }

    public static string Execute()
    {
        var log = new StringBuilder();
        EnsureFolder("Assets/Prefabs/Heroes");
        EnsureFolder("Assets/Prefabs/Allies");
        EnsureFolder("Assets/Prefabs/Enemies");

        foreach (var s in Specs)
        {
            string defPath = "Assets/Data/Units/" + s.defName + ".asset";
            var def = AssetDatabase.LoadAssetAtPath<UnitDefinition>(defPath);
            if (!def) { log.AppendLine(s.prefabName + ": falta " + defPath); continue; }
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(s.modelPath);
            if (!model) { log.AppendLine(s.prefabName + ": falta modelo " + s.modelPath); continue; }

            var root = new GameObject(s.prefabName);
            root.layer = LayerMask.NameToLayer("Unit");
            try { root.tag = s.tag; } catch { log.AppendLine(s.prefabName + ": tag " + s.tag + " no existe"); }

            var visual = new GameObject("Visual");
            visual.transform.SetParent(root.transform, false);
            if (def.canFly) visual.transform.localPosition = Vector3.up * def.flyHeight;

            var modelInstance = Object.Instantiate(model);
            modelInstance.name = "Model";
            modelInstance.transform.SetParent(visual.transform, false);

            // --- Escala y orientación ---
            Vector3 initialScale = modelInstance.transform.localScale;
            Bounds b0 = RenderBounds(modelInstance);
            float scale = b0.size.y > 0.001f ? def.heightMeters / b0.size.y : 1f;
            modelInstance.transform.localScale = initialScale * scale;

            Vector3 forward = Vector3.forward;
            Transform foot = FindBone(modelInstance.transform, "L_Foot", "mixamorig:LeftFoot");
            Transform toe = FindBone(modelInstance.transform, "L_ToeBase", "mixamorig:LeftToeBase");
            if (foot && toe)
            {
                forward = toe.position - foot.position;
                forward.y = 0f;
                if (forward.sqrMagnitude > 0.0001f)
                {
                    forward.Normalize();
                    modelInstance.transform.rotation = Quaternion.FromToRotation(forward, Vector3.forward) * modelInstance.transform.rotation;
                    log.AppendLine($"{s.prefabName}: forward original {forward}");
                }
            }

            Bounds b1 = RenderBounds(modelInstance);
            modelInstance.transform.position -= Vector3.up * b1.min.y;
            log.AppendLine($"{s.prefabName}: escala {scale:F3}, altura {RenderBounds(modelInstance).size.y:F2} m");

            // --- Animator + Avatar ---
            if (!string.IsNullOrEmpty(s.controller))
            {
                Avatar avatar = null;
                if (!string.IsNullOrEmpty(s.avatarPath)) avatar = AssetDatabase.LoadAssetAtPath<Avatar>(s.avatarPath);
                else
                {
                    foreach (var o in AssetDatabase.LoadAllAssetsAtPath(s.modelPath)) if (o is Avatar a && a.isHuman) avatar = a;
                }
                var animator = visual.AddComponent<Animator>();
                animator.runtimeAnimatorController = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(s.controller);
                animator.avatar = avatar;
                animator.applyRootMotion = false;
                animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                log.AppendLine($"{s.prefabName}: animator avatar={(avatar ? avatar.name : "NULL")}");
            }

            // --- Arma emparentada a la mano derecha ---
            Transform weapon = null;
            Transform muzzle = null;
            if (!string.IsNullOrEmpty(s.weaponPath))
            {
                var weaponAsset = AssetDatabase.LoadAssetAtPath<GameObject>(s.weaponPath);
                var hand = FindBone(modelInstance.transform, "R_Hand", "mixamorig:RightHand", "RightHand");
                if (weaponAsset && hand)
                {
                    var w = Object.Instantiate(weaponAsset);
                    w.name = "Weapon_" + weaponAsset.name;
                    var wb = RenderBounds(w);
                    float size = s.weaponAxis == "X" ? wb.size.x : s.weaponAxis == "Y" ? wb.size.y : wb.size.z;
                    float wScale = size > 0.001f ? s.weaponLength / size : 1f;
                    w.transform.localScale *= wScale;
                    if (s.weaponAxis == "X") w.transform.rotation = Quaternion.Euler(0f, 90f, 0f);
                    else if (s.weaponAxis == "Y") w.transform.rotation = Quaternion.identity;
                    else w.transform.rotation = Quaternion.identity;

                    w.transform.position = hand.position + Vector3.forward * 0.12f + Vector3.up * 0.02f;
                    w.transform.SetParent(hand, true);
                    weapon = w.transform;

                    muzzle = new GameObject("Muzzle").transform;
                    muzzle.SetParent(weapon, false);
                    muzzle.localPosition = new Vector3(0f, 0f, s.weaponLength * 0.5f);
                }
                else log.AppendLine($"{s.prefabName}: no se pudo emparentar el arma (asset={weaponAsset != null} mano={hand != null})");
            }

            // --- Componentes de gameplay ---
            var agent = root.AddComponent<NavMeshAgent>();
            agent.speed = def.moveSpeed;
            agent.angularSpeed = 720f;
            agent.acceleration = 16f;
            agent.radius = 0.45f;
            agent.height = Mathf.Max(1f, def.heightMeters);
            agent.baseOffset = 0f;
            agent.stoppingDistance = 0.5f;
            agent.obstacleAvoidanceType = ObstacleAvoidanceType.LowQualityObstacleAvoidance;

            var rb = root.AddComponent<Rigidbody>();
            rb.isKinematic = true;
            rb.useGravity = false;

            var col = root.AddComponent<CapsuleCollider>();
            col.radius = 0.42f;
            col.height = Mathf.Max(1f, def.heightMeters);
            col.center = new Vector3(0f, col.height * 0.5f, 0f);

            var stats = root.AddComponent<UnitStats>();
            var so = new SerializedObject(stats);
            so.FindProperty("definition").objectReferenceValue = def;
            so.ApplyModifiedPropertiesWithoutUndo();

            var combat = root.AddComponent<UnitCombat>();
            if (muzzle)
            {
                var sco = new SerializedObject(combat);
                sco.FindProperty("muzzle").objectReferenceValue = muzzle;
                sco.ApplyModifiedPropertiesWithoutUndo();
            }

            root.AddComponent<UnitAbilityCaster>();
            root.AddComponent<HighGroundModifier>();

            var driver = root.AddComponent<UnitAnimationDriver>();
            var dso = new SerializedObject(driver);
            dso.FindProperty("visualRoot").objectReferenceValue = visual.transform;
            if (weapon) dso.FindProperty("weapon").objectReferenceValue = weapon;
            var visAnim = visual.GetComponent<Animator>();
            if (visAnim) dso.FindProperty("animator").objectReferenceValue = visAnim;
            dso.ApplyModifiedPropertiesWithoutUndo();

            var hb = root.AddComponent<HealthBar>();
            var hso = new SerializedObject(hb);
            hso.FindProperty("heightOffset").floatValue = def.heightMeters + 0.5f + (def.canFly ? def.flyHeight : 0f);
            hso.ApplyModifiedPropertiesWithoutUndo();

            if (def.faction == Faction.Ascended) root.AddComponent<EnemyPatrol>();

            string path = "Assets/" + s.folder + "/" + s.prefabName + ".prefab";
            var saved = PrefabUtility.SaveAsPrefabAsset(root, path);
            Object.DestroyImmediate(root);
            log.AppendLine($"{s.prefabName}: prefab -> {path} ({(saved ? "OK" : "FALLÓ")})");
        }

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        return log.ToString();
    }
}

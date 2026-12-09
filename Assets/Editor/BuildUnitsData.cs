using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using InterventionWars.Units;

public static class BuildUnitsData
{
    static AbilityDefinition Ab(string name, AbilityEffect effect, float cd, float radius, float magnitude, float duration, float castRange = 20f, float delay = 0f, bool autoCast = true, string desc = "")
        => new AbilityDefinition { abilityName = name, effect = effect, cooldown = cd, radius = radius, magnitude = magnitude, duration = duration, castRange = castRange, delay = delay, autoCast = autoCast, description = desc };

    static UnitDefinition Make(string fileName, string unitName, string role, Faction faction, UnitRole urole,
        float hp, float shield, float speed, float range, float dmg, DamageType dt, float aps, float vision, float height,
        StealthLevel stealth = StealthLevel.Low, bool fly = false, float flyHeight = 0f, float hps = 0f, float healRadius = 0f,
        List<AbilityDefinition> abilities = null, List<string> items = null)
    {
        string path = "Assets/Data/Units/" + fileName + ".asset";
        var def = AssetDatabase.LoadAssetAtPath<UnitDefinition>(path);
        bool isNew = def == null;
        if (isNew) def = ScriptableObject.CreateInstance<UnitDefinition>();

        def.unitName = unitName;
        def.roleDescription = role;
        def.faction = faction;
        def.role = urole;
        def.maxHealth = hp;
        def.maxShield = shield;
        def.moveSpeed = speed;
        def.attackRange = range;
        def.damage = dmg;
        def.damageType = dt;
        def.attacksPerSecond = aps;
        def.visionRange = vision;
        def.heightMeters = height;
        def.stealth = stealth;
        def.canFly = fly;
        def.flyHeight = flyHeight;
        def.healPerSecond = hps;
        def.healRadius = healRadius;
        def.abilities = abilities ?? new List<AbilityDefinition>();
        def.items = items ?? new List<string>();

        if (isNew) AssetDatabase.CreateAsset(def, path);
        else EditorUtility.SetDirty(def);
        return def;
    }

    static void EnsureTag(string tag)
    {
        var so = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/TagManager.asset")[0]);
        var tags = so.FindProperty("tags");
        for (int i = 0; i < tags.arraySize; i++) if (tags.GetArrayElementAtIndex(i).stringValue == tag) return;
        tags.InsertArrayElementAtIndex(tags.arraySize);
        tags.GetArrayElementAtIndex(tags.arraySize - 1).stringValue = tag;
        so.ApplyModifiedProperties();
    }

    static void EnsureLayer(string layer)
    {
        var so = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/TagManager.asset")[0]);
        var layers = so.FindProperty("layers");
        for (int i = 0; i < layers.arraySize; i++) if (layers.GetArrayElementAtIndex(i).stringValue == layer) return;
        for (int i = 8; i < layers.arraySize; i++)
        {
            var el = layers.GetArrayElementAtIndex(i);
            if (string.IsNullOrEmpty(el.stringValue)) { el.stringValue = layer; so.ApplyModifiedProperties(); return; }
        }
        Debug.LogWarning("[BuildUnitsData] No hay hueco de layer libre para " + layer);
    }

    public static string Execute()
    {
        if (!AssetDatabase.IsValidFolder("Assets/Data")) AssetDatabase.CreateFolder("Assets", "Data");
        if (!AssetDatabase.IsValidFolder("Assets/Data/Units")) AssetDatabase.CreateFolder("Assets/Data", "Units");

        EnsureTag("Hero"); EnsureTag("Ally"); EnsureTag("Enemy");
        EnsureLayer("Unit"); EnsureLayer("Ground");

        // ---------- HÉROES ----------
        Make("UD_MateoGris", "Mateo \"Gris\" Mendoza", "Comandante / Apoyo y Fortificación", Faction.Coalition, UnitRole.Hero,
            650, 0, 4.5f, 18f, 28f, DamageType.Ballistic, 1.1f, 20f, 1.82f, StealthLevel.Low,
            abilities: new List<AbilityDefinition>
            {
                Ab("Comando Táctico", AbilityEffect.AreaCombatBuff, 25f, 10f, 0.2f, 8f, desc: "Aura +20% velocidad de ataque y resistencia a infantería cercana."),
                Ab("Llamado de Artillería", AbilityEffect.AreaDamage, 45f, 8f, 120f, 0.6f, 40f, 3f, desc: "Bombardeo en el área marcada."),
                Ab("Muro Aegis", AbilityEffect.SpawnBarrier, 40f, 6f, 1f, 10f, 12f, 0f, false, "Barrera de energía temporal."),
                Ab("Fortificación Inmediata", AbilityEffect.Utility, 30f, 5f, 0f, 0f, 10f, 0f, false, "Acelera construcción/reparación (prototipo).")
            },
            items: new List<string> { "Baliza de Reabastecimiento", "Cargas C4" });

        Make("UD_ValeriaCerbero", "Valeria \"Cerbero\" Rivas", "Ingeniera / Blindados y Mechas", Faction.Coalition, UnitRole.Hero,
            720, 0, 4.2f, 15f, 42f, DamageType.Thermal, 0.85f, 18f, 1.75f, StealthLevel.Low,
            abilities: new List<AbilityDefinition>
            {
                Ab("Sobrecarga de Blindaje", AbilityEffect.AreaShield, 30f, 8f, 120f, 8f, desc: "Escudo electromagnético a unidades cercanas."),
                Ab("Despliegue de Mecha Titan", AbilityEffect.Utility, 90f, 4f, 0f, 0f, 8f, 0f, false, "Invoca el mecha bípode Mamut (prototipo)."),
                Ab("Drones de Reparación", AbilityEffect.AreaHeal, 25f, 12f, 20f, 5f, desc: "Repara unidades aliadas en área."),
                Ab("Pulso Disruptor", AbilityEffect.Stun, 35f, 10f, 0f, 3f, 16f, desc: "Carga EMP que aturde máquinas.")
            },
            items: new List<string> { "Estación de Reparación", "Batería de Energía" });

        Make("UD_DiegoGaleon", "Diego \"Galeón\" Cruz", "Piloto / Reconocimiento y Ataque Aéreo", Faction.Coalition, UnitRole.Hero,
            520, 0, 5.5f, 16f, 22f, DamageType.Rapid, 2.2f, 26f, 1.78f, StealthLevel.Low,
            abilities: new List<AbilityDefinition>
            {
                Ab("Niebla de Radar", AbilityEffect.VisionDebuff, 35f, 18f, 0.6f, 8f, 30f, desc: "Ciega sensores enemigos en un sector."),
                Ab("Pasada de Caza VTOL", AbilityEffect.AreaDamage, 60f, 10f, 140f, 0.5f, 40f, 2.5f, desc: "Ataque aéreo lineal con misiles."),
                Ab("Dron de Revelación", AbilityEffect.Reveal, 30f, 20f, 0f, 8f, desc: "Revela unidades ocultas en el sector."),
                Ab("Acelerar Extracción", AbilityEffect.AreaMoveSpeedBuff, 40f, 12f, 0.4f, 10f, desc: "Aumenta velocidad de transporte de aliados cercanos.")
            },
            items: new List<string> { "Dron de Mapeo Táctico", "Cápsula de Evacuación" });

        // ---------- ALIADOS ----------
        Make("UD_DonRamiro", "Don Ramiro \"El Guía\" Cano", "Explorador Baqueano Local", Faction.Coalition, UnitRole.Ally,
            350, 0, 5.0f, 20f, 30f, DamageType.Ballistic, 0.55f, 30f, 1.68f, StealthLevel.High,
            abilities: new List<AbilityDefinition>
            {
                Ab("Conocimiento del Terreno", AbilityEffect.Reveal, 25f, 25f, 0f, 6f, desc: "Revela atajos y enemigos ocultos en la niebla."),
                Ab("Paso Sigiloso", AbilityEffect.AreaStealth, 30f, 12f, 0.5f, 10f, desc: "Reduce la detección de los escuadrones cercanos."),
                Ab("Señal de Suministros", AbilityEffect.Utility, 20f, 10f, 0f, 0f, 10f, 0f, false, "Marca alijos ocultos en el mapa (prototipo).")
            });

        Make("UD_DraSofia", "Dra. Sofía \"Especialista\" Hinojosa", "Médica Militar y Científica", Faction.Coalition, UnitRole.Ally,
            380, 0, 4.5f, 12f, 12f, DamageType.Ballistic, 1.0f, 18f, 1.65f, StealthLevel.Low, false, 0f, 25f, 6f,
            new List<AbilityDefinition>
            {
                Ab("Campo de Curación Quirúrgico", AbilityEffect.AreaHeal, 20f, 10f, 25f, 6f, desc: "Nanomedicina que regenera infantería cercana."),
                Ab("Inyección de Adrenalina", AbilityEffect.AreaMoveSpeedBuff, 25f, 8f, 0.35f, 6f, desc: "Buff temporal de velocidad."),
                Ab("Análisis de Vulnerabilidad", AbilityEffect.ArmorBreak, 20f, 4f, 0.35f, 8f, 12f, desc: "Reduce la armadura de un enemigo.")
            });

        Make("UD_DronChispas", "Dron \"Chispas\"", "Reconocimiento y Hackeo Aéreo", Faction.Coalition, UnitRole.Ally,
            220, 0, 6.5f, 10f, 8f, DamageType.Rapid, 1.5f, 35f, 0.6f, StealthLevel.Medium, true, 3.5f,
            abilities: new List<AbilityDefinition>
            {
                Ab("Escaneo Térmico", AbilityEffect.Reveal, 20f, 22f, 0f, 8f, desc: "Revela unidades invisibles y minas en la niebla."),
                Ab("Pulso de Hackeo", AbilityEffect.Stun, 30f, 8f, 0f, 4f, 14f, desc: "Desactiva torretas y acelera la captura de inhibidores."),
                Ab("Señal de Distracción", AbilityEffect.Lure, 35f, 20f, 0f, 5f, desc: "Atrae patrullas enemigas hacia el dron.")
            });

        // ---------- ENEMIGOS ----------
        Make("UD_SkeletonSoldier", "Soldado Esqueleto Ascendido", "Infantería Básica / Patrulla", Faction.Ascended, UnitRole.Enemy,
            180, 0, 4.0f, 15f, 14f, DamageType.Plasma, 1.0f, 18f, 1.80f, StealthLevel.Low,
            abilities: new List<AbilityDefinition>
            {
                Ab("Alerta de Refuerzos", AbilityEffect.Utility, 20f, 25f, 0f, 0f, 0f, 0f, false, "El cono de visión dispara la alerta y llama refuerzos (EnemyPatrol).")
            });

        Make("UD_BlazonGuardian", "Guardián Blasonado Ascendido", "Unidad Pesada / Antiblindaje", Faction.Ascended, UnitRole.Enemy,
            950, 0, 3.2f, 14f, 55f, DamageType.AntiArmor, 0.7f, 20f, 2.10f, StealthLevel.Low,
            abilities: new List<AbilityDefinition>
            {
                Ab("Impacto Sísmico", AbilityEffect.Stun, 25f, 8f, 40f, 3f, 10f, desc: "Golpea el suelo aturdiendo infantería y vehículos."),
                Ab("Carga de Ruptura", AbilityEffect.Leap, 30f, 5f, 60f, 2.5f, 18f, desc: "Embestida frontal contra Muros Aegis."),
                Ab("Condensador de Plasma", AbilityEffect.SelfHeal, 40f, 3f, 150f, 0f, desc: "Auto-reparación parcial.")
            });

        Make("UD_AscendedPraetorian", "Pretoriano Ascendido", "Comandante Elite / Jefe Final", Faction.Ascended, UnitRole.Enemy,
            2400, 800, 4.3f, 16f, 75f, DamageType.Heavy, 0.9f, 26f, 2.30f, StealthLevel.Low,
            abilities: new List<AbilityDefinition>
            {
                Ab("Aura de Dominio", AbilityEffect.AreaDamageSpeedBuff, 30f, 14f, 0.25f, 10f, desc: "Potencia daño y velocidad de las tropas cercanas."),
                Ab("Salto Gravitatorio", AbilityEffect.Leap, 35f, 7f, 150f, 3f, 25f, desc: "Salta sobre la retaguardia aturdiendo al caer."),
                Ab("Escudo de Gravitones", AbilityEffect.Invulnerable, 50f, 3f, 0f, 6f, desc: "Invulnerabilidad frontal temporal.")
            });

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        return "UnitDefinitions creados/actualizados en Assets/Data/Units. Tags Hero/Ally/Enemy y layers Unit/Ground asegurados.";
    }
}

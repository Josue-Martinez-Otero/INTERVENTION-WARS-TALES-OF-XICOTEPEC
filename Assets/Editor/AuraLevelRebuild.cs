using System;
using UnityEngine;

namespace InterventionWars.EditorTools
{
    /// <summary>
    /// Lanzador de los builders de nivel ya existentes (sin modificarlos) y utilidades de auditoría.
    /// Cada método ejecuta un solo builder para aislar fallos.
    /// </summary>
    public static class AuraLevelRebuild
    {
        static void Run(string name, Func<string> builder)
        {
            string result;
            try { result = builder(); }
            catch (Exception e) { result = "EX " + e.GetType().Name + ": " + e.Message + "\n" + e.StackTrace; }
            Debug.Log($"[Rebuild] {name}\n{result}");
        }

        // ---------------- NIVEL 1 ----------------
        public static void L1Terrain() => Run("N1 terreno", BuildLevel1Terrain.Execute);
        public static void L1Veg() => Run("N1 vegetacion", BuildLevel1Vegetation.Execute);
        public static void L1Water() => Run("N1 agua+subbosque", BuildLevel1WaterAndUnderstory.Execute);
        public static void L1Tactical()
        {
            Run("N1 tactica · Place", BuildLevel1TacticalLayer.Place);
            Run("N1 tactica · Bake", BuildLevel1TacticalLayer.Bake);
            Run("N1 tactica · SpawnUnits", BuildLevel1TacticalLayer.SpawnUnits);
        }

        // ---------------- NIVEL 2 ----------------
        public static void L2Terrain() => Run("N2 terreno", BuildLevel2Terrain.Execute);
        public static void L2Trail() => Run("N2 trocha", Level2TrailCut.Execute);
        public static void L2Water() => Run("N2 agua+vegetacion", BuildLevel2WaterAndUnderstory.Execute);
        public static void L2Dam() => Run("N2 presa", Level2DamCrest.Execute);
        public static void L2Tactical() => Run("N2 capa tactica", BuildLevel2TacticalLayer.Execute);

        // ---------------- NIVEL 3 ----------------
        public static void L3Terrain() => Run("N3 terreno", BuildLevel3Terrain.Execute);
        public static void L3Bastion() => Run("N3 bastion", Level3Bastion.Execute);
        public static void L3Veg() => Run("N3 vegetacion", BuildLevel3Vegetation.Execute);
        public static void L3Shield() => Run("N3 generadores", BuildLevel3ShieldGenerators.Execute);
        public static void L3Tactical() => Run("N3 capa tactica", BuildLevel3TacticalLayer.Execute);

        // ---------------- ÁRBOLES ----------------
        public static void Trees() => Run("Prefabs de arbol", RebuildTreePrefabsBaked.Execute);

        // ---------------- ECONOMÍA ----------------
        public static void Wire() => Run("Cableado de economía", () =>
        {
            InterventionWars.EditorTools.WireEconomyScenes.Run();
            return "montaje de escenas ejecutado";
        });
    }
}

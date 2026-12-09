using UnityEngine;

namespace InterventionWars.EditorTools
{
    /// <summary>Lanzador rápido del tallador de trochas: Execute({"level":"1"}).</summary>
    public static class AuraRunTrailBuild
    {
        public static void Execute(Newtonsoft.Json.Linq.JObject args)
        {
            string level = (args != null && args["level"] != null) ? args["level"].ToString() : "1";
            switch (level)
            {
                case "2": BuildLevelTrails.Build2(); break;
                case "3": BuildLevelTrails.Build3(); break;
                default: BuildLevelTrails.Build1(); break;
            }
        }
    }
}

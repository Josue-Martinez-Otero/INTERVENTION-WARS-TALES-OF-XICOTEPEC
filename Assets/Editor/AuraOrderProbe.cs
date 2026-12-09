using System.Text;
using InterventionWars.UI;
using InterventionWars.Units;
using UnityEngine;

namespace InterventionWars.EditorTools
{
    /// <summary>
    /// Sonda de la capa de órdenes en Play Mode. Comprueba dos cosas que fallaban:
    ///  A) que un clic sobre terreno dentro de un volumen de niebla resuelva contra el terreno
    ///     y no contra la cara del BoxCollider trigger;
    ///  B) que apuntar a un Ascendido resuelva como objetivo de ataque y fije el target.
    /// No deja nada en la escena: el enemigo de prueba se destruye al terminar.
    /// </summary>
    public static class AuraOrderProbe
    {
        public static void Execute()
        {
            var log = new StringBuilder();

            if (!Application.isPlaying) { Debug.Log("[PROBE] hay que estar en Play Mode"); return; }

            var commander = Object.FindAnyObjectByType<SquadCommander>();
            var cam = Camera.main;
            if (!commander || !cam) { Debug.Log("[PROBE] falta SquadCommander o cámara"); return; }

            var terrain = Terrain.activeTerrain;
            var hero = SquadLeader.Instance ? SquadLeader.Instance.transform : null;

            log.AppendLine($"[PROBE] cámara en ({cam.transform.position.x:F0},{cam.transform.position.y:F0},{cam.transform.position.z:F0})" +
                           (hero ? $" héroe en ({hero.position.x:F0},{hero.position.z:F0})" : ""));

            // ---------------------------------------------------------- A) terreno dentro de niebla
            foreach (var name in new[] { "TP_ZonaEmboscada", "TP_Inhibidor_02" })
            {
                var marker = GameObject.Find(name);
                if (!marker) { log.AppendLine($"[PROBE] A: falta {name}"); continue; }

                Vector3 requested = marker.transform.position;
                if (terrain) requested.y = terrain.SampleHeight(requested) + terrain.transform.position.y;

                Vector3 screen3 = cam.WorldToScreenPoint(requested);
                if (screen3.z <= 0f) { log.AppendLine($"[PROBE] A {name}: fuera del frustum, se omite"); continue; }
                Vector2 screen = screen3;

                bool ok = commander.TryResolveOrderTarget(screen, out Vector3 resolved, out UnitStats target);
                float err = Vector3.Distance(requested, resolved);
                log.AppendLine($"[PROBE] A {name}: ok={ok} error={err:F1} m resuelto=({resolved.x:F0},{resolved.z:F0}) " +
                               $"pedido=({requested.x:F0},{requested.z:F0}) ataque={(target ? target.DisplayName : "-")}");
            }

            // ---------------------------------------------------------- B) apuntar a un Ascendido
            var prefabPath = "Assets/Prefabs/Enemies/Enemy_SkeletonSoldier.prefab";
            var asset = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
            if (!asset) { log.AppendLine("[PROBE] B: falta " + prefabPath); Debug.Log(log.ToString()); return; }

            Vector3 forward = Vector3.ProjectOnPlane(cam.transform.forward, Vector3.up).normalized;
            if (forward.sqrMagnitude < 0.01f) forward = Vector3.forward;
            Vector3 spawn = cam.transform.position + forward * 30f;
            spawn.y = terrain ? terrain.SampleHeight(spawn) + terrain.transform.position.y : spawn.y;

            var testEnemy = Object.Instantiate(asset, spawn, Quaternion.identity);
            var stats = testEnemy.GetComponentInChildren<UnitStats>();
            if (!stats) stats = testEnemy.AddComponent<UnitStats>();

            Vector2 enemyScreen = cam.WorldToScreenPoint(stats.transform.position + Vector3.up * 0.8f);
            bool okB = commander.TryResolveOrderTarget(enemyScreen, out Vector3 hitPoint, out UnitStats resolvedTarget);
            log.AppendLine($"[PROBE] B objetivo: ok={okB} resuelto={(resolvedTarget ? resolvedTarget.DisplayName : "null")} " +
                           $"esperado={stats.DisplayName} bando={stats.Faction}");

            TacticalFeedback.Instance?.SetCursor(hitPoint, resolvedTarget != null, true);
            var cursorGo = TacticalFeedback.Instance ? TacticalFeedback.Instance.transform.Find("OrderCursor") : null;
            string cursorInfo = "sin cursor";
            if (cursorGo)
            {
                var line = cursorGo.GetComponent<LineRenderer>();
                cursorInfo = line ? $"enabled={line.enabled} color={line.startColor} material={line.material.name}" : "sin LineRenderer";
            }
            log.AppendLine($"[PROBE] B cursor: {cursorInfo}");

            commander.IssueOrderAt(enemyScreen);

            int withTarget = 0, squadCount = 0;
            foreach (var unit in UnitStats.All)
            {
                if (!unit || unit.IsDead || unit.Faction != Faction.Coalition) continue;
                squadCount++;
                var combat = unit.GetComponent<UnitCombat>();
                if (combat && combat.Target == stats) withTarget++;
            }

            int markers = 0;
            if (TacticalFeedback.Instance)
                foreach (Transform child in TacticalFeedback.Instance.transform)
                    if (child.name.StartsWith("Marker_Attack")) markers++;

            log.AppendLine($"[PROBE] B ataque: unidades={squadCount} conObjetivo={withTarget} marcadoresAtaque={markers}");

            Object.DestroyImmediate(testEnemy);
            log.AppendLine("[PROBE] enemigo de prueba destruido");
            Debug.Log(log.ToString());
        }
    }
}

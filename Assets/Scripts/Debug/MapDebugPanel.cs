using System.Collections.Generic;
using InterventionWars.DebugTools;
using InterventionWars.Environment;
using InterventionWars.Units;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace InterventionWars.DebugTools
{
    /// <summary>
    /// Panel de depuración del GDD §06 (tecla F1): carga de escenarios, teletransporte a puntos tácticos,
    /// alternado de niebla/radios de visión y spawn de entidades en la posición del cursor.
    /// </summary>
    public class MapDebugPanel : MonoBehaviour
    {
        [Header("Escenarios (deben estar en Build Settings)")]
        [SerializeField] private string[] levelScenes = { "Level1_FogForest", "Level2_HydroDam", "Level3_CrestBastion", "Sandbox_TestMap" };

        [Header("Prefabs de entidades")]
        [SerializeField] private GameObject[] heroPrefabs;
        [SerializeField] private GameObject[] allyPrefabs;
        [SerializeField] private GameObject[] enemyPrefabs;

        [Header("Comportamiento")]
        [SerializeField] private Key toggleKey = Key.F1;
        [SerializeField] private bool visibleOnStart;
        [SerializeField] private LayerMask groundMask = ~0;
        [SerializeField] private float spawnRingRadius = 1.6f;

        private GameObject panelRoot;
        private RectTransform teleportContent;
        private Text statusText;
        private GameObject pendingPrefab;
        private Vector2 dragStart;
        private bool dragging;

        private static MapDebugPanel instance;

        private void Awake()
        {
            if (instance && instance != this) { Destroy(gameObject); return; }
            instance = this;

            EnsureEventSystem();
            BuildUI();
            SceneManager.sceneLoaded += OnSceneLoaded;
            panelRoot.SetActive(visibleOnStart);
            SetStatus("F1: mostrar/ocultar panel de depuración");
        }

        private void OnDestroy()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            if (instance == this) instance = null;
        }

        // Los TacticalPoint se registran en su propio OnEnable, que puede ejecutarse
        // despues del Awake de este panel: se reconstruye la lista en Start, cuando
        // ya se han registrado todos los de la escena.
        private void Start() => RebuildTeleportButtons();

        private void OnSceneLoaded(Scene s, LoadSceneMode mode)
        {
            if (teleportContent) RebuildTeleportButtons();
            Debug.Log($"[MapDebugPanel] Escena cargada: {s.name}");
        }

        private static void EnsureEventSystem()
        {
            if (FindAnyObjectByType<EventSystem>()) return;
            var es = new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
            DontDestroyOnLoad(es);
        }

        private void Update()
        {
            var kb = Keyboard.current;
            if (kb != null && kb[toggleKey].wasPressedThisFrame)
            {
                panelRoot.SetActive(!panelRoot.activeSelf);
                SetStatus(panelRoot.activeSelf ? "Panel abierto" : "F1: abrir panel de depuración");
            }
            if (pendingPrefab) HandleSpawnClick();
        }

        // ---------------------------------------------------------------- SPAWN
        private void HandleSpawnClick()
        {
            var mouse = Mouse.current;
            if (mouse == null || !mouse.leftButton.wasPressedThisFrame) return;
            if (EventSystem.current && EventSystem.current.IsPointerOverGameObject()) return;

            var cam = Camera.main;
            if (!cam) { SetStatus("No hay Main Camera para el spawn"); return; }
            Vector3 screen = mouse.position.ReadValue();
            Ray ray = cam.ScreenPointToRay(screen);
            Vector3 point;
            if (Physics.Raycast(ray, out RaycastHit hit, 3000f, groundMask))
                point = hit.point;
            else if (Physics.Raycast(new Ray(ray.origin, Vector3.down), out RaycastHit down, 1000f, groundMask))
                point = down.point;
            else
                point = ray.origin + ray.direction * 60f;

            if (NavMesh.SamplePosition(point, out NavMeshHit nav, 6f, NavMesh.AllAreas)) point = nav.position;

            var go = Instantiate(pendingPrefab, point, Quaternion.identity);
            go.name = pendingPrefab.name + " (spawn)";
            var combat = go.GetComponent<UnitCombat>();
            if (combat == null) go.AddComponent<UnitCombat>();
            Debug.Log($"[MapDebugPanel] Spawn de {pendingPrefab.name} en {point}");
            SetStatus($"Spawn: {pendingPrefab.name} en ({point.x:F0}, {point.y:F0}, {point.z:F0})");
            pendingPrefab = null;
        }

        private void ArmSpawn(GameObject prefab)
        {
            pendingPrefab = prefab;
            SetStatus($"Haz clic en el terreno para colocar {prefab.name}");
        }

        private void SpawnEnemyGroup()
        {
            if (enemyPrefabs == null || enemyPrefabs.Length == 0) return;
            var cam = Camera.main;
            if (!cam) return;
            Vector3 center = cam.transform.position + cam.transform.forward * 25f;
            center.y = 0f;
            if (NavMesh.SamplePosition(center, out NavMeshHit nav, 40f, NavMesh.AllAreas)) center = nav.position;
            for (int i = 0; i < enemyPrefabs.Length; i++)
            {
                if (!enemyPrefabs[i]) continue;
                float ang = i * Mathf.PI * 2f / enemyPrefabs.Length;
                Vector3 p = center + new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang)) * spawnRingRadius;
                if (NavMesh.SamplePosition(p, out NavMeshHit n, 6f, NavMesh.AllAreas)) p = n.position;
                Instantiate(enemyPrefabs[i], p, Quaternion.identity);
            }
            Debug.Log($"[MapDebugPanel] Grupo enemigo spawneado en {center}");
            SetStatus("Grupo enemigo desplegado (Esqueleto, Guardián, Pretoriano)");
        }

        // ------------------------------------------------------------ TELEPORT
        private void RebuildTeleportButtons()
        {
            if (!teleportContent) return;
            for (int i = teleportContent.childCount - 1; i >= 0; i--) Destroy(teleportContent.GetChild(i).gameObject);

            if (TacticalPoint.All.Count == 0)
            {
                AddLabel(teleportContent, "· esta escena no tiene TacticalPoint", 14, new Color(0.8f, 0.8f, 0.8f));
                return;
            }
            foreach (var tp in new List<TacticalPoint>(TacticalPoint.All))
            {
                if (!tp) continue;
                var captured = tp;
                MakeButton(teleportContent, $"{captured.Category}: {captured.Label}", () => TeleportTo(captured.transform.position, captured.Label));
            }
        }

        private void TeleportTo(Vector3 position, string label)
        {
            var cam = Camera.main;
            if (cam)
            {
                var rig = cam.GetComponent<RTSCameraFocusTarget>();
                if (rig)
                {
                    // El rig (RTSCameraController) ya fija posicion y rotacion: un LookAtPoint
                    // añadido aqui dejaria la camara clavada y sin orbita manual.
                    rig.FocusOn(position);
                }
                else
                {
                    cam.transform.position = position + new Vector3(0f, 30f, -24f);
                    var look = cam.GetComponent<LookAtPoint>();
                    if (!look) look = cam.gameObject.AddComponent<LookAtPoint>();
                    look.SetTarget(position);
                }
            }

            int moved = 0;
            foreach (var u in new List<UnitStats>(UnitStats.All))
            {
                if (!u || u.IsDead || u.Faction != Faction.Coalition || u.Role != UnitRole.Hero) continue;
                float ang = moved * Mathf.PI * 2f / 3f;
                Vector3 p = position + new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang)) * 3f;
                if (NavMesh.SamplePosition(p, out NavMeshHit nav, 8f, NavMesh.AllAreas)) p = nav.position;
                var agent = u.GetComponent<NavMeshAgent>();
                if (agent && agent.isOnNavMesh) agent.Warp(p); else u.transform.position = p;
                moved++;
            }
            Debug.Log($"[MapDebugPanel] Teletransporte a '{label}' en {position} ({moved} héroes)");
            SetStatus($"Teletransporte: {label} ({moved} héroes)");
        }

        // ------------------------------------------------------------------ UI
        private void BuildUI()
        {
            var canvasGO = new GameObject("MapDebugCanvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            canvasGO.transform.SetParent(transform, false);
            var canvas = canvasGO.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 500;
            var scaler = canvasGO.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;

            panelRoot = new GameObject("Panel", typeof(Image), typeof(VerticalLayoutGroup), typeof(ContentSizeFitter));
            panelRoot.transform.SetParent(canvasGO.transform, false);
            var rt = panelRoot.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0f, 1f);
            rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = new Vector2(12f, -12f);
            rt.sizeDelta = new Vector2(360f, 900f);
            var bg = panelRoot.GetComponent<Image>();
            bg.color = new Color(0.05f, 0.07f, 0.1f, 0.92f);
            var vlg = panelRoot.GetComponent<VerticalLayoutGroup>();
            vlg.padding = new RectOffset(10, 10, 10, 10);
            vlg.spacing = 4f;
            vlg.childForceExpandHeight = false;
            vlg.childForceExpandWidth = true;
            vlg.childControlHeight = true;
            vlg.childControlWidth = true;
            var fitter = panelRoot.GetComponent<ContentSizeFitter>();
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            AddLabel(panelRoot.transform, "INTERVENTION WARS — DEBUG MAPA", 17, new Color(1f, 0.85f, 0.4f));
            statusText = AddLabel(panelRoot.transform, "", 13, new Color(0.7f, 0.9f, 1f));

            AddLabel(panelRoot.transform, "— Escenario —", 14, Color.white);
            foreach (var scene in levelScenes)
            {
                string captured = scene;
                MakeButton(panelRoot.transform, "Cargar " + captured, () => LoadLevel(captured));
            }

            AddLabel(panelRoot.transform, "— Teletransporte táctico —", 14, Color.white);
            var teleportGO = new GameObject("TeleportList", typeof(VerticalLayoutGroup), typeof(ContentSizeFitter));
            teleportGO.transform.SetParent(panelRoot.transform, false);
            var tlg = teleportGO.GetComponent<VerticalLayoutGroup>();
            tlg.spacing = 3f;
            tlg.childForceExpandHeight = false;
            tlg.childForceExpandWidth = true;
            tlg.childControlHeight = true;
            tlg.childControlWidth = true;
            teleportGO.GetComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            teleportContent = teleportGO.GetComponent<RectTransform>();
            RebuildTeleportButtons();

            AddLabel(panelRoot.transform, "— Visibilidad —", 14, Color.white);
            MakeToggle(panelRoot.transform, "Niebla atmosférica", RenderSettings.fog, v => { RenderSettings.fog = v; Debug.Log($"[MapDebugPanel] Niebla = {v}"); SetStatus($"Niebla atmosférica: {(v ? "ON" : "OFF")}"); });
            MakeToggle(panelRoot.transform, "Radios de sigilo y conos de visión", DebugVisuals.ShowRanges, DebugVisuals.SetShowRanges);

            AddLabel(panelRoot.transform, "— Entidades (spawn en cursor) —", 14, Color.white);
            AddPrefabButtons("Héroes", heroPrefabs);
            AddPrefabButtons("Aliados", allyPrefabs);
            MakeButton(panelRoot.transform, "Grupo enemigo (Esqueleto + Guardián + Pretoriano)", SpawnEnemyGroup);
            MakeButton(panelRoot.transform, "Limpiar unidades spawneadas", ClearSpawned);

            AddLabel(panelRoot.transform, "F1 para cerrar", 12, new Color(0.7f, 0.7f, 0.7f));
        }

        private void AddPrefabButtons(string label, GameObject[] prefabs)
        {
            if (prefabs == null) return;
            foreach (var p in prefabs)
            {
                if (!p) continue;
                var captured = p;
                MakeButton(panelRoot.transform, $"{label}: {captured.name}", () => ArmSpawn(captured));
            }
        }

        private void ClearSpawned()
        {
            int n = 0;
            foreach (var u in new List<UnitStats>(UnitStats.All))
            {
                if (!u || !u.name.Contains("(spawn)")) continue;
                Destroy(u.gameObject);
                n++;
            }
            Debug.Log($"[MapDebugPanel] Unidades de prueba eliminadas: {n}");
            SetStatus($"Unidades de prueba eliminadas: {n}");
        }

        private void LoadLevel(string sceneName)
        {
            if (!Application.CanStreamedLevelBeLoaded(sceneName))
            {
                Debug.LogWarning($"[MapDebugPanel] La escena '{sceneName}' no está en Build Settings. Añádela en File > Build Profiles/Scenes.");
                SetStatus($"'{sceneName}' no está en Build Settings todavía");
                return;
            }
            Debug.Log($"[MapDebugPanel] Cargando escenario {sceneName}");
            SceneManager.LoadScene(sceneName);
        }

        private void SetStatus(string msg) { if (statusText) statusText.text = msg; }

        private Text AddLabel(Transform parent, string text, int size, Color color)
        {
            var go = new GameObject("Label", typeof(Text), typeof(LayoutElement));
            go.transform.SetParent(parent, false);
            var t = go.GetComponent<Text>();
            t.text = text;
            t.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            t.fontSize = size;
            t.color = color;
            t.horizontalOverflow = HorizontalWrapMode.Wrap;
            t.verticalOverflow = VerticalWrapMode.Overflow;
            go.GetComponent<LayoutElement>().minHeight = size + 4f;
            return t;
        }

        private Button MakeButton(Transform parent, string label, UnityEngine.Events.UnityAction action)
        {
            var go = new GameObject("Button", typeof(Image), typeof(Button), typeof(LayoutElement));
            go.transform.SetParent(parent, false);
            go.GetComponent<Image>().color = new Color(0.16f, 0.22f, 0.3f, 0.95f);
            go.GetComponent<LayoutElement>().minHeight = 28f;
            var btn = go.GetComponent<Button>();
            btn.targetGraphic = go.GetComponent<Image>();
            btn.onClick.AddListener(action);

            var txtGO = new GameObject("Text", typeof(Text));
            txtGO.transform.SetParent(go.transform, false);
            var txt = txtGO.GetComponent<Text>();
            txt.text = label;
            txt.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            txt.fontSize = 14;
            txt.color = Color.white;
            txt.alignment = TextAnchor.MiddleLeft;
            var trt = txtGO.GetComponent<RectTransform>();
            trt.anchorMin = Vector2.zero;
            trt.anchorMax = Vector2.one;
            trt.offsetMin = new Vector2(8f, 0f);
            trt.offsetMax = new Vector2(-4f, 0f);
            return btn;
        }

        private void MakeToggle(Transform parent, string label, bool initial, UnityEngine.Events.UnityAction<bool> onChanged)
        {
            var go = new GameObject("Toggle", typeof(Image), typeof(Toggle), typeof(LayoutElement));
            go.transform.SetParent(parent, false);
            go.GetComponent<LayoutElement>().minHeight = 26f;
            var bg = go.GetComponent<Image>();
            bg.color = new Color(0.16f, 0.22f, 0.3f, 0.95f);

            var check = new GameObject("Checkmark", typeof(Image));
            check.transform.SetParent(go.transform, false);
            check.GetComponent<Image>().color = new Color(0.3f, 0.9f, 0.5f, 0.9f);
            var crt = check.GetComponent<RectTransform>();
            crt.anchorMin = new Vector2(0f, 0.25f);
            crt.anchorMax = new Vector2(0f, 0.75f);
            crt.pivot = new Vector2(0f, 0.5f);
            crt.anchoredPosition = new Vector2(8f, 0f);
            crt.sizeDelta = new Vector2(16f, 0f);

            var txtGO = new GameObject("Text", typeof(Text));
            txtGO.transform.SetParent(go.transform, false);
            var txt = txtGO.GetComponent<Text>();
            txt.text = label;
            txt.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            txt.fontSize = 14;
            txt.color = Color.white;
            txt.alignment = TextAnchor.MiddleLeft;
            var trt = txtGO.GetComponent<RectTransform>();
            trt.anchorMin = Vector2.zero;
            trt.anchorMax = Vector2.one;
            trt.offsetMin = new Vector2(34f, 0f);
            trt.offsetMax = new Vector2(-4f, 0f);

            var toggle = go.GetComponent<Toggle>();
            toggle.targetGraphic = bg;
            toggle.graphic = check.GetComponent<Image>();
            toggle.isOn = initial;
            toggle.onValueChanged.AddListener(onChanged);
        }
    }

    /// <summary>Apuntado simple de cámara para el teletransporte (sustituible por RTSCameraController).</summary>
    public class LookAtPoint : MonoBehaviour
    {
        private Vector3? target;
        public void SetTarget(Vector3 p) => target = p;
        private void LateUpdate()
        {
            if (!target.HasValue) return;
            var dir = target.Value - transform.position;
            if (dir.sqrMagnitude > 0.01f) transform.rotation = Quaternion.LookRotation(dir);
        }
    }

    /// <summary>Contrato opcional para la cámara RTS: si existe, el panel delega el encuadre.</summary>
    public class RTSCameraFocusTarget : MonoBehaviour
    {
        public virtual void FocusOn(Vector3 worldPosition)
        {
            transform.position = worldPosition + new Vector3(0f, 30f, -24f);
        }
    }
}

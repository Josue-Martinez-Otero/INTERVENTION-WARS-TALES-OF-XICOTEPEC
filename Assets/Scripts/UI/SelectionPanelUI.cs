using System.Collections.Generic;
using InterventionWars.Building;
using InterventionWars.Units;
using UnityEngine;
using UnityEngine.UI;

namespace InterventionWars.UI
{
    /// <summary>
    /// GDD §05.3: panel inferior central de inspección. Muestra retrato, nombre, barras de
    /// HP/escudo y estadísticas de la unidad o estructura seleccionada, o la cuadrícula de
    /// iconos cuando hay un escuadrón seleccionado. Estilo Halo Wars: retrato en placa con
    /// inicial, nombre en oro y barras finas con marco.
    /// </summary>
    public class SelectionPanelUI : MonoBehaviour
    {
        [SerializeField] private int squadColumns = 6;

        public UnitStats SelectedUnit { get; private set; }
        public BuildableStructure SelectedStructure { get; private set; }
        public IReadOnlyList<UnitStats> SelectedSquad => squad;

        private readonly List<UnitStats> squad = new List<UnitStats>();

        private Text nameText, roleText, statsText, footerText, hpText, shieldText, initialText;
        private Image portrait, hpBar, shieldBar;
        private RectTransform shieldRow, squadGrid;
        private readonly List<Image> squadIcons = new List<Image>();
        private readonly List<Text> squadLabels = new List<Text>();

        public void Build(RectTransform parent)
        {
            var root = parent;

            // Retrato con inicial
            var portraitRT = UiKit.Plate(root, "Portrait", new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(12f, -12f),
                                         new Vector2(90f, 90f), new Color(0.09f, 0.14f, 0.20f, 0.98f), shadow: false);
            portrait = portraitRT.GetComponent<Image>();

            var initialRT = UiKit.Stretch(portraitRT, "Initial", 0f, 0f, 0f, 0f);
            initialText = UiKit.Label(initialRT, "—", 40, new Color(1f, 1f, 1f, 0.25f), TextAnchor.MiddleCenter, FontStyle.Bold);

            // Nombre y rol
            var nameRT = UiKit.Anchor(root, "Name", new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(114f, -12f), new Vector2(300f, 24f));
            nameText = UiKit.Label(nameRT, "Sin selección", 17, UiKit.AccentColor, TextAnchor.MiddleLeft, FontStyle.Bold);

            var roleRT = UiKit.Anchor(root, "Role", new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(114f, -36f), new Vector2(300f, 14f));
            roleText = UiKit.Label(roleRT, string.Empty, 11, UiKit.NeutralColor, TextAnchor.MiddleLeft);

            // Barras
            hpBar = UiKit.Gauge(root, "HpBack", new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(114f, -54f),
                                new Vector2(310f, 20f), UiKit.AllyColor, out _, out hpText, 11);

            shieldBar = UiKit.Gauge(root, "ShieldBack", new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(114f, -78f),
                                    new Vector2(310f, 12f), UiKit.SuppliedColor, out _, out shieldText, 10);
            shieldRow = shieldBar.transform.parent as RectTransform;

            // Estadísticas (derecha)
            var statsRT = UiKit.Anchor(root, "Stats", new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-14f, -12f), new Vector2(220f, 78f));
            statsText = UiKit.Label(statsRT, string.Empty, 12, UiKit.TextColor, TextAnchor.UpperRight);
            statsText.horizontalOverflow = HorizontalWrapMode.Wrap;

            // Pie
            var footerRT = UiKit.Anchor(root, "Footer", new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(114f, 10f), new Vector2(320f, 16f));
            footerText = UiKit.Label(footerRT, string.Empty, 11, UiKit.NeutralColor, TextAnchor.MiddleLeft);

            // Cuadrícula de escuadrón
            squadGrid = UiKit.Anchor(root, "Squad", new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(114f, 10f), new Vector2(320f, 18f));
            squadGrid.gameObject.SetActive(false);

            Clear();
        }

        public void Show(UnitStats unit)
        {
            SelectedUnit = unit;
            SelectedStructure = null;
            squad.Clear();
            if (unit) squad.Add(unit);
            if (squadGrid) squadGrid.gameObject.SetActive(false);
            Refresh();
        }

        public void ShowStructure(BuildableStructure structure)
        {
            SelectedStructure = structure;
            SelectedUnit = null;
            squad.Clear();
            if (squadGrid) squadGrid.gameObject.SetActive(false);
            Refresh();
        }

        public void ShowSquad(IReadOnlyList<UnitStats> units)
        {
            squad.Clear();
            SelectedUnit = null;
            SelectedStructure = null;
            if (units != null)
                for (int i = 0; i < units.Count; i++)
                    if (units[i] && !units[i].IsDead) squad.Add(units[i]);

            if (squad.Count > 0) SelectedUnit = squad[0];
            RebuildSquad();
            Refresh();
        }

        public void Clear()
        {
            SelectedUnit = null;
            SelectedStructure = null;
            squad.Clear();
            if (squadGrid) squadGrid.gameObject.SetActive(false);

            if (nameText) { nameText.text = "Sin selección"; nameText.color = UiKit.NeutralColor; }
            if (roleText) roleText.text = "Clic izquierdo sobre una unidad · arrastra para varias";
            if (statsText) statsText.text = string.Empty;
            if (footerText) footerText.text = string.Empty;
            if (hpText) hpText.text = string.Empty;
            if (shieldText) shieldText.text = string.Empty;
            if (initialText) { initialText.text = "—"; initialText.color = new Color(1f, 1f, 1f, 0.25f); }
            if (hpBar) UiKit.SetBar(hpBar, 0f);
            if (shieldBar) UiKit.SetBar(shieldBar, 0f);
            if (shieldRow) shieldRow.gameObject.SetActive(false);
            if (portrait) portrait.color = new Color(0.09f, 0.14f, 0.20f, 0.98f);
        }

        private void RebuildSquad()
        {
            if (!squadGrid) return;
            squadGrid.gameObject.SetActive(squad.Count > 1);

            while (squadIcons.Count < squad.Count)
            {
                var rt = UiKit.Rect(squadGrid, "Icon");
                var img = rt.gameObject.AddComponent<Image>();
                img.sprite = UiKit.PanelSprite;
                img.type = Image.Type.Sliced;
                img.color = UiKit.AllyColor;
                img.raycastTarget = false;
                squadIcons.Add(img);

                var labelRT = UiKit.Stretch(rt, "Label", 2f, 2f, 0f, 0f);
                squadLabels.Add(UiKit.Label(labelRT, string.Empty, 10, new Color(0f, 0f, 0f, 0.85f), TextAnchor.MiddleCenter, FontStyle.Bold));
            }

            for (int i = 0; i < squadIcons.Count; i++)
            {
                bool used = i < squad.Count;
                squadIcons[i].gameObject.SetActive(used);
                if (!used) continue;

                var rt = squadIcons[i].rectTransform;
                int col = i % Mathf.Max(1, squadColumns);
                rt.anchorMin = rt.anchorMax = new Vector2(0f, 0f);
                rt.pivot = new Vector2(0f, 0f);
                rt.anchoredPosition = new Vector2(col * 24f, 0f);
                rt.sizeDelta = new Vector2(20f, 16f);
                squadLabels[i].text = (i + 1).ToString();
            }
        }

        private void Update() => Refresh();

        private void Refresh()
        {
            if (SelectedStructure) { RefreshStructure(SelectedStructure); return; }
            if (!SelectedUnit) return;
            if (SelectedUnit.IsDead) { Clear(); return; }

            bool ally = SelectedUnit.Faction == Faction.Coalition;
            nameText.text = SelectedUnit.DisplayName;
            nameText.color = ally ? UiKit.AccentColor : UiKit.DangerColor;

            var definition = SelectedUnit.Definition;
            roleText.text = definition
                ? $"{definition.role} · {definition.damageType}"
                : string.Empty;

            if (initialText)
            {
                string display = SelectedUnit.DisplayName;
                initialText.text = string.IsNullOrEmpty(display) ? "?" : display.Substring(0, 1).ToUpperInvariant();
                initialText.color = new Color(1f, 1f, 1f, 0.85f);
            }
            portrait.color = ally ? new Color(0.10f, 0.24f, 0.30f, 0.98f) : new Color(0.26f, 0.12f, 0.12f, 0.98f);

            float hp = SelectedUnit.MaxHealth > 0f ? SelectedUnit.CurrentHealth / SelectedUnit.MaxHealth : 0f;
            UiKit.SetBar(hpBar, hp);
            hpBar.color = hp > 0.5f ? UiKit.AllyColor : hp > 0.25f ? UiKit.AccentColor : UiKit.DangerColor;
            hpText.text = $"HP {SelectedUnit.CurrentHealth:F0} / {SelectedUnit.MaxHealth:F0}";

            bool hasShield = SelectedUnit.MaxShield > 0f || SelectedUnit.CurrentShield > 0f;
            shieldRow.gameObject.SetActive(hasShield);
            if (hasShield)
            {
                float shield = SelectedUnit.MaxShield > 0f ? SelectedUnit.CurrentShield / SelectedUnit.MaxShield : 1f;
                UiKit.SetBar(shieldBar, Mathf.Clamp01(shield));
                shieldText.text = $"ESCUDO {SelectedUnit.CurrentShield:F0}";
            }

            statsText.text = definition
                ? $"Daño {definition.damage:F0} · Rango {definition.attackRange:F0} m\n" +
                  $"Vel. ataque {definition.attacksPerSecond:F1}/s · Vel. {definition.moveSpeed:F1} m/s\n" +
                  $"Visión {definition.visionRange:F0} m · Crítico {definition.critChance:P0}"
                : string.Empty;

            footerText.text = squad.Count > 1
                ? $"Escuadrón: {squad.Count} unidades · {squad[0].DisplayName}"
                : string.Empty;
        }

        private void RefreshStructure(BuildableStructure s)
        {
            if (!s) { Clear(); return; }
            nameText.text = s.DisplayName;
            nameText.color = s.IsOperational ? UiKit.AccentColor : new Color(1f, 0.75f, 0.3f, 1f);
            portrait.color = s.IsOperational ? new Color(0.10f, 0.24f, 0.18f, 0.98f) : new Color(0.28f, 0.22f, 0.10f, 0.98f);

            if (initialText)
            {
                initialText.text = s.Kind.ToString().Substring(0, 1).ToUpperInvariant();
                initialText.color = new Color(1f, 1f, 1f, 0.85f);
            }

            roleText.text = $"Estructura · {s.Kind}";

            if (s.IsOperational)
            {
                UiKit.SetBar(hpBar, s.HealthNormalized);
                hpBar.color = s.HealthNormalized > 0.5f ? UiKit.AllyColor : UiKit.DangerColor;
                hpText.text = $"HP {s.Health:F0} / {s.MaxHealth:F0}";
            }
            else
            {
                UiKit.SetBar(hpBar, s.BuildProgress);
                hpBar.color = UiKit.AccentColor;
                hpText.text = $"Construyendo {s.BuildProgress:P0}";
            }
            shieldRow.gameObject.SetActive(false);

            statsText.text = $"Coste {s.Cost}";
            var queue = s.GetComponent<UnitProductionQueue>();
            footerText.text = queue && queue.IsProducing
                ? $"Produciendo: {queue.CurrentName} {queue.CurrentProgress:P0} (cola {queue.QueueLength})"
                : string.Empty;
        }
    }
}

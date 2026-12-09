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
    /// iconos cuando hay un escuadrón seleccionado.
    /// </summary>
    public class SelectionPanelUI : MonoBehaviour
    {
        [SerializeField] private int squadColumns = 3;

        public UnitStats SelectedUnit { get; private set; }
        public BuildableStructure SelectedStructure { get; private set; }
        public IReadOnlyList<UnitStats> SelectedSquad => squad;

        private readonly List<UnitStats> squad = new List<UnitStats>();

        private Text nameText, statsText, footerText, hpText, shieldText;
        private Image portrait, hpBar, hpBack, shieldBar;
        private RectTransform shieldRow, squadGrid;
        private readonly List<Image> squadIcons = new List<Image>();
        private readonly List<Text> squadLabels = new List<Text>();

        public void Build(RectTransform parent)
        {
            var root = parent;

            // Retrato
            var portraitRT = UiKit.Anchor(root, "Portrait", new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(10f, -10f), new Vector2(84f, 84f), UiKit.NeutralColor);
            portrait = portraitRT.GetComponent<Image>();

            // Nombre
            var nameRT = UiKit.Anchor(root, "Name", new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(104f, -12f), new Vector2(300f, 26f));
            nameText = UiKit.Label(nameRT, "Sin selección", 18, UiKit.AccentColor, TextAnchor.MiddleLeft, FontStyle.Bold);
            nameText.rectTransform.anchorMin = Vector2.zero;
            nameText.rectTransform.anchorMax = Vector2.one;

            // HP
            var hpBackRT = UiKit.Anchor(root, "HpBack", new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(104f, -42f), new Vector2(300f, 18f), new Color(0f, 0f, 0f, 0.6f));
            hpBack = hpBackRT.GetComponent<Image>();
            hpBar = UiKit.Bar(hpBackRT, "HpFill", UiKit.AllyColor);
            UiKit.SetBar(hpBar, 1f);
            var hpLabelRT = UiKit.Stretch(hpBackRT, "HpText", 6f, 6f, 0f, 0f);
            hpText = UiKit.Label(hpLabelRT, "HP —", 12, Color.white, TextAnchor.MiddleLeft);

            // Escudo
            var shieldBackRT = UiKit.Anchor(root, "ShieldBack", new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(104f, -64f), new Vector2(300f, 10f), new Color(0f, 0f, 0f, 0.6f));
            shieldRow = shieldBackRT;
            shieldBar = UiKit.Bar(shieldBackRT, "ShieldFill", UiKit.SuppliedColor);
            UiKit.SetBar(shieldBar, 1f);
            var shieldLabelRT = UiKit.Stretch(shieldBackRT, "ShieldText", 6f, 6f, 0f, 0f);
            shieldText = UiKit.Label(shieldLabelRT, "ESC —", 10, Color.white, TextAnchor.MiddleLeft);

            // Estadísticas
            var statsRT = UiKit.Anchor(root, "Stats", new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-10f, -12f), new Vector2(330f, 62f));
            statsText = UiKit.Label(statsRT, string.Empty, 13, UiKit.TextColor, TextAnchor.UpperRight);
            statsText.horizontalOverflow = HorizontalWrapMode.Wrap;

            // Pie (producción / construcción)
            var footerRT = UiKit.Anchor(root, "Footer", new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(10f, 8f), new Vector2(parent.rect.width - 20f, 20f));
            footerText = UiKit.Label(footerRT, string.Empty, 12, UiKit.NeutralColor, TextAnchor.MiddleLeft);

            // Cuadrícula de escuadrón
            squadGrid = UiKit.Anchor(root, "Squad", new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(10f, 30f), new Vector2(220f, 60f));
            squadGrid.gameObject.SetActive(false);

            Clear();
        }

        public void Show(UnitStats unit)
        {
            SelectedUnit = unit;
            SelectedStructure = null;
            squad.Clear();
            if (unit) squad.Add(unit);
            squadGrid.gameObject.SetActive(false);
            Refresh();
        }

        public void ShowStructure(BuildableStructure structure)
        {
            SelectedStructure = structure;
            SelectedUnit = null;
            squad.Clear();
            squadGrid.gameObject.SetActive(false);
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
            if (statsText) statsText.text = "Clic en una unidad o estructura";
            if (footerText) footerText.text = string.Empty;
            if (hpText) hpText.text = "HP —";
            if (shieldText) shieldText.text = "ESC —";
            if (hpBar) UiKit.SetBar(hpBar, 0f);
            if (shieldBar) UiKit.SetBar(shieldBar, 0f);
            if (shieldRow) shieldRow.gameObject.SetActive(false);
            if (portrait) portrait.color = UiKit.NeutralColor;
        }

        private void RebuildSquad()
        {
            if (!squadGrid) return;
            squadGrid.gameObject.SetActive(squad.Count > 1);

            while (squadIcons.Count < squad.Count)
            {
                var rt = UiKit.Rect(squadGrid, "Icon");
                var img = rt.gameObject.AddComponent<Image>();
                img.color = UiKit.AllyColor;
                squadIcons.Add(img);
                var labelRT = UiKit.Stretch(rt, "Label", 2f, 2f, 0f, 0f);
                squadLabels.Add(UiKit.Label(labelRT, string.Empty, 11, Color.black, TextAnchor.MiddleCenter));
            }

            for (int i = 0; i < squadIcons.Count; i++)
            {
                bool used = i < squad.Count;
                squadIcons[i].gameObject.SetActive(used);
                if (!used) continue;
                var rt = squadIcons[i].rectTransform;
                int col = i % Mathf.Max(1, squadColumns);
                int row = i / Mathf.Max(1, squadColumns);
                rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
                rt.pivot = new Vector2(0f, 1f);
                rt.anchoredPosition = new Vector2(col * 32f, -row * 32f);
                rt.sizeDelta = new Vector2(28f, 28f);
                squadLabels[i].text = (i + 1).ToString();
            }
        }

        private void Update() => Refresh();

        private void Refresh()
        {
            if (SelectedStructure) { RefreshStructure(SelectedStructure); return; }
            if (!SelectedUnit) return;
            if (SelectedUnit.IsDead) { Clear(); return; }

            nameText.text = SelectedUnit.DisplayName;
            nameText.color = SelectedUnit.Faction == Faction.Coalition ? UiKit.AccentColor : UiKit.DangerColor;
            portrait.color = SelectedUnit.Faction == Faction.Coalition ? UiKit.AllyColor : new Color(0.85f, 0.35f, 0.3f, 1f);

            float hp = SelectedUnit.MaxHealth > 0f ? SelectedUnit.CurrentHealth / SelectedUnit.MaxHealth : 0f;
            UiKit.SetBar(hpBar, hp);
            hpText.text = $"HP {SelectedUnit.CurrentHealth:F0}/{SelectedUnit.MaxHealth:F0}";

            bool hasShield = SelectedUnit.MaxShield > 0f || SelectedUnit.CurrentShield > 0f;
            shieldRow.gameObject.SetActive(hasShield);
            if (hasShield)
            {
                float sh = SelectedUnit.MaxShield > 0f ? SelectedUnit.CurrentShield / SelectedUnit.MaxShield : 1f;
                UiKit.SetBar(shieldBar, Mathf.Clamp01(sh));
                shieldText.text = $"ESC {SelectedUnit.CurrentShield:F0}";
            }

            var def = SelectedUnit.Definition;
            statsText.text = def
                ? $"{def.roleDescription}\nDaño {def.damage:F0} · Rango {def.attackRange:F0} m · Rol {def.role}"
                : string.Empty;

            if (squad.Count > 1)
                footerText.text = $"Escuadrón: {squad.Count} unidades · {squad[0].DisplayName}";
            else
                footerText.text = string.Empty;
        }

        private void RefreshStructure(BuildableStructure s)
        {
            if (!s) { Clear(); return; }
            nameText.text = s.DisplayName;
            nameText.color = s.IsOperational ? UiKit.AccentColor : new Color(1f, 0.75f, 0.3f, 1f);
            portrait.color = s.IsOperational ? UiKit.AllyColor : new Color(0.9f, 0.75f, 0.3f, 1f);

            if (s.IsOperational)
            {
                UiKit.SetBar(hpBar, s.HealthNormalized);
                hpText.text = $"HP {s.Health:F0}/{s.MaxHealth:F0}";
            }
            else
            {
                UiKit.SetBar(hpBar, s.BuildProgress);
                hpText.text = $"Construyendo {s.BuildProgress:P0}";
            }
            shieldRow.gameObject.SetActive(false);

            statsText.text = $"Estructura · {s.Kind}\nCoste {s.Cost}";
            var queue = s.GetComponent<UnitProductionQueue>();
            footerText.text = queue && queue.IsProducing
                ? $"Produciendo: {queue.CurrentName} {queue.CurrentProgress:P0} (cola {queue.QueueLength})"
                : string.Empty;
        }
    }
}

using System.Collections.Generic;
using InterventionWars.Units;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace InterventionWars.UI
{
    /// <summary>
    /// GDD §05.4: cuadrícula 3×3 del panel inferior derecho. Con un héroe seleccionado muestra
    /// sus 4 habilidades activas (con cooldown radial) y sus 2 ítems RTS; con ingeniero o
    /// estructura seleccionada el HUD deja el sitio al menú de construcción.
    /// </summary>
    public class AbilityBarUI : MonoBehaviour
    {
        private const int SlotCount = 9;

        [SerializeField] private int columns = 3;
        [SerializeField] private float slotSize = 84f;
        [SerializeField] private float slotSpacing = 8f;

        private Text header;
        private RectTransform grid;
        private readonly Button[] buttons = new Button[SlotCount];
        private readonly Text[] labels = new Text[SlotCount];
        private readonly Image[] cooldowns = new Image[SlotCount];

        private UnitStats owner;
        private UnitAbilityCaster caster;
        private float nextRefresh;

        public UnitStats Owner => owner;
        public bool HasHero => owner && caster;

        public void Build(RectTransform parent)
        {
            var headerRT = UiKit.Anchor(parent, "Header", new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(8f, -6f), new Vector2(parent.rect.width - 16f, 20f));
            header = UiKit.Label(headerRT, "HABILIDADES", 14, UiKit.AccentColor, TextAnchor.MiddleLeft, FontStyle.Bold);

            grid = UiKit.Anchor(parent, "Grid", new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(8f, -28f), new Vector2(parent.rect.width - 16f, parent.rect.height - 36f));

            for (int i = 0; i < SlotCount; i++)
            {
                int index = i;
                var btn = UiKit.Button(grid, $"Slot{i}", UiKit.PanelAccent, 12, out Text label);
                btn.onClick.AddListener(() => OnSlotClicked(index));

                var rt = btn.GetComponent<RectTransform>();
                rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
                rt.pivot = new Vector2(0f, 1f);
                int col = i % columns;
                int row = i / columns;
                rt.sizeDelta = new Vector2(slotSize, slotSize);
                rt.anchoredPosition = new Vector2(col * (slotSize + slotSpacing), -row * (slotSize + slotSpacing));

                var cdRT = UiKit.Rect(rt, "Cooldown");
                var cd = cdRT.gameObject.AddComponent<Image>();
                cd.color = new Color(0f, 0f, 0f, 0.65f);
                cdRT.anchorMin = Vector2.zero;
                cdRT.anchorMax = Vector2.one;
                cdRT.offsetMin = Vector2.zero;
                cdRT.offsetMax = Vector2.zero;
                cdRT.SetAsLastSibling();

                buttons[i] = btn;
                labels[i] = label;
                cooldowns[i] = cd;
            }

            Clear();
        }

        public void BindHero(UnitStats unit)
        {
            owner = unit;
            caster = unit ? unit.GetComponent<UnitAbilityCaster>() : null;
            RefreshStatic();
        }

        public void Clear()
        {
            owner = null;
            caster = null;
            RefreshStatic();
        }

        private void RefreshStatic()
        {
            if (!grid) return;
            if (header) header.text = HasHero ? $"HABILIDADES · {owner.DisplayName}" : "SIN HÉROE SELECCIONADO";

            var abilities = HasHero ? caster.Abilities : null;
            var items = HasHero && owner.Definition ? owner.Definition.items : null;

            for (int i = 0; i < SlotCount; i++)
            {
                bool ability = abilities != null && i < abilities.Count;
                bool item = items != null && i >= 4 && i - 4 < items.Count;
                bool used = ability || item;

                buttons[i].gameObject.SetActive(used);
                cooldowns[i].gameObject.SetActive(ability);
                if (!used) continue;

                if (ability)
                {
                    string key = i switch { 0 => "Q · ", 1 => "W · ", 2 => "E · ", 3 => "R · ", _ => string.Empty };
                    labels[i].text = $"{key}{abilities[i].abilityName}";
                    labels[i].fontSize = 11;
                }
                else
                {
                    labels[i].text = $"ÍTEM\n{items[i - 4]}";
                    labels[i].fontSize = 12;
                }
            }
        }

        private void Update()
        {
            var kb = Keyboard.current;
            if (kb != null && HasHero && !PointerBusy())
            {
                if (kb.qKey.wasPressedThisFrame) OnSlotClicked(0);
                if (kb.wKey.wasPressedThisFrame) OnSlotClicked(1);
                if (kb.eKey.wasPressedThisFrame) OnSlotClicked(2);
                if (kb.rKey.wasPressedThisFrame) OnSlotClicked(3);
            }

            if (!HasHero || !grid) return;
            if (Time.time < nextRefresh) return;
            nextRefresh = Time.time + 0.1f;

            var abilities = caster.Abilities;
            for (int i = 0; i < abilities.Count && i < 4; i++)
            {
                float total = Mathf.Max(0.1f, abilities[i].cooldown);
                float remaining = caster.RemainingCooldown(i);
                float frac = Mathf.Clamp01(remaining / total);
                var rt = cooldowns[i].rectTransform;
                rt.anchorMin = Vector2.zero;
                rt.anchorMax = Vector2.one;
                rt.offsetMin = new Vector2(0f, 0f);
                rt.offsetMax = new Vector2(0f, -((1f - frac) * slotSize));
                cooldowns[i].gameObject.SetActive(frac > 0.01f);
                UiKit.SetInteractableColors(buttons[i], caster.IsReady(i));
            }
        }

        private static bool PointerBusy()
        {
            var es = UnityEngine.EventSystems.EventSystem.current;
            return es && es.IsPointerOverGameObject();
        }

        private void OnSlotClicked(int index)
        {
            if (!HasHero) return;
            var abilities = caster.Abilities;
            if (index < abilities.Count && index < 4) { UseAbility(index); return; }
            int itemIndex = index - 4;
            if (itemIndex >= 0) UseItem(itemIndex);
        }

        private void UseAbility(int index)
        {
            Vector3 point = caster.transform.position + caster.transform.forward * 4f;
            var combat = owner.GetComponent<UnitCombat>();
            if (combat && combat.Target) point = combat.Target.transform.position;
            bool ok = caster.TryCast(index, point);
            Debug.Log($"[HUD] Habilidad {(ok ? "lanzada" : "no disponible")}: {caster.Abilities[index].abilityName}");
        }

        /// <summary>Ítems especiales RTS del GDD §05.4: baliza, C4 y dron de mapeo.</summary>
        private void UseItem(int itemIndex)
        {
            var def = owner ? owner.Definition : null;
            if (def == null || itemIndex < 0 || itemIndex >= def.items.Count) return;
            string item = def.items[itemIndex];
            string lower = item.ToLowerInvariant();

            if (lower.Contains("baliza") || lower.Contains("reabastec"))
            {
                foreach (var u in UnitStats.All)
                    if (u && !u.IsDead && u.Faction == Faction.Coalition &&
                        Vector3.Distance(u.transform.position, owner.transform.position) <= 20f)
                        u.Heal(u.MaxHealth * 0.3f);
                Debug.Log($"[HUD] '{item}': reabastecimiento aliado en 20 m");
            }
            else if (lower.Contains("c4") || lower.Contains("carga"))
            {
                foreach (var u in UnitStats.All)
                    if (u && !u.IsDead && u.Faction == Faction.Ascended &&
                        Vector3.Distance(u.transform.position, owner.transform.position) <= 12f)
                        u.TakeDamage(60f, owner, false);
                Debug.Log($"[HUD] '{item}': cargas detonadas en 12 m");
            }
            else if (lower.Contains("dron") || lower.Contains("mapeo"))
            {
                foreach (var u in UnitStats.All)
                    if (u && !u.IsDead && u.Faction == Faction.Ascended)
                        u.Reveal(20f);
                Debug.Log($"[HUD] '{item}': dron de mapeo revela enemigos 20 s");
            }
            else
            {
                Debug.Log($"[HUD] Ítem '{item}' activado (prototipo)");
            }
        }
    }
}

using System.Collections.Generic;
using InterventionWars.Building;
using InterventionWars.Economy;
using UnityEngine;
using UnityEngine.UI;

namespace InterventionWars.UI
{
    /// <summary>
    /// GDD §05.4: menú de construcción del HUD. Una cuadrícula de botones por estructura del
    /// catálogo, con tooltip de coste y deshabilitado cuando no hay Suministros/Energía.
    /// </summary>
    public class BuildMenuUI : MonoBehaviour
    {
        [SerializeField] private int columns = 3;
        [SerializeField] private bool buildAtRuntime = true;

        private BuildingSystem building;
        private RectTransform grid;
        private Text header;
        private readonly List<Button> buttons = new List<Button>();
        private readonly List<Text> labels = new List<Text>();
        private float nextRefresh;

        public bool IsVisible => grid && grid.gameObject.activeInHierarchy;

        public void Build(RectTransform parent)
        {
            var headerRT = UiKit.Anchor(parent, "Header", new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(8f, -6f), new Vector2(parent.rect.width - 16f, 20f));
            header = UiKit.Label(headerRT, "CONSTRUCCIÓN", 14, UiKit.AccentColor, TextAnchor.MiddleLeft, FontStyle.Bold);

            grid = UiKit.Anchor(parent, "Grid", new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(8f, -28f), new Vector2(parent.rect.width - 16f, parent.rect.height - 36f));

            building = BuildingSystem.Instance ? BuildingSystem.Instance : FindAnyObjectByType<BuildingSystem>();
            Rebuild();
            SetVisible(false);
        }

        public void SetVisible(bool visible)
        {
            if (!grid) return;
            grid.gameObject.SetActive(visible);
            if (header) header.gameObject.SetActive(visible);
            if (visible) Rebuild();
        }

        public void Toggle() => SetVisible(!IsVisible);

        private void Rebuild()
        {
            if (!grid) return;
            if (!building) building = FindAnyObjectByType<BuildingSystem>();
            int count = building ? building.CatalogCount() : 0;

            while (buttons.Count < count)
            {
                var btn = UiKit.Button(grid, "Build", UiKit.PanelAccent, 12, out Text text);
                int index = buttons.Count;
                btn.onClick.AddListener(() => OnBuildClicked(index));
                var rt = btn.GetComponent<RectTransform>();
                rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
                rt.pivot = new Vector2(0f, 1f);
                buttons.Add(btn);
                labels.Add(text);
            }

            for (int i = 0; i < buttons.Count; i++)
            {
                bool used = i < count;
                buttons[i].gameObject.SetActive(used);
                if (!used) continue;

                int col = i % Mathf.Max(1, columns);
                int row = i / Mathf.Max(1, columns);
                var rt = buttons[i].GetComponent<RectTransform>();
                rt.sizeDelta = new Vector2(104f, 58f);
                rt.anchoredPosition = new Vector2(col * 110f, -row * 64f);

                RefreshLabel(i);
            }
        }

        private void RefreshLabel(int index)
        {
            if (!building || index >= buttons.Count) return;
            var prefab = index < building.Catalog.Count ? building.Catalog[index] : null;
            string name = building.CatalogName(index) ?? "—";
            var structure = prefab ? prefab.GetComponent<BuildableStructure>() : null;
            var cost = structure ? structure.Cost : default;

            labels[index].text = $"{name}\n{cost.supplies:F0} Sum · {cost.energy:F0} Ene";
            labels[index].fontSize = 11;

            bool affordable = !ResourceManager.Instance || ResourceManager.Instance.CanAfford(cost);
            UiKit.SetInteractableColors(buttons[index], affordable);
        }

        private void OnBuildClicked(int index)
        {
            if (!building) building = BuildingSystem.Instance ? BuildingSystem.Instance : FindAnyObjectByType<BuildingSystem>();
            if (!building) return;
            bool started = building.BeginPlacement(index);
            Debug.Log($"[BuildMenu] {(started ? "Colocación iniciada" : "No se pudo iniciar la colocación")} (índice {index})");
        }

        private void Update()
        {
            if (!IsVisible) return;
            if (Time.time < nextRefresh) return;
            nextRefresh = Time.time + 0.25f;
            for (int i = 0; i < buttons.Count; i++)
                if (buttons[i] && buttons[i].gameObject.activeSelf) RefreshLabel(i);
        }
    }
}

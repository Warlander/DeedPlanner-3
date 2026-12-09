using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using Warlander.Deedplanner.Ui.Widgets;

namespace Warlander.Deedplanner.Editing
{
    public class ToolsUpdaterView : MonoBehaviour, IToolsUpdaterView
    {
        [SerializeField] private Toggle _calculateMaterialsToggle = null;
        [SerializeField] private Toggle _mapWarningsToggle = null;

        [SerializeField] private RectTransform _calculateMaterialsPanelTransform = null;
        [SerializeField] private RectTransform _mapWarningsPanelTransform = null;

        [SerializeField] private UnityList _warningsList = null;

        [SerializeField] private Toggle _buildingAllLevelsMaterialsToggle = null;
        [SerializeField] private Toggle _buildingCurrentLevelMaterialsToggle = null;
        [SerializeField] private Toggle _roomCurrentLevelMaterialsToggle = null;
        [SerializeField] private Toggle _areaAllLevelsMaterialsToggle = null;
        [SerializeField] private Toggle _areaCurrentLevelMaterialsToggle = null;

        [SerializeField] private Button _calculateMapMaterialsButton = null;
        [SerializeField] private AreaSelectionBadgeView _areaSelectionBadgePrefab = null;

        public event Action<ToolsMode> ModeChanged;
        public event Action<ToolsMaterialsScope> MaterialsScopeChanged;
        public event Action MaterialsCalculationRequested;

        private AreaSelectionOverlay _areaSelection;

        private void Awake()
        {
            _calculateMaterialsToggle.onValueChanged.AddListener(toggled => OnModeToggled(toggled, ToolsMode.MaterialsCalculator));
            _mapWarningsToggle.onValueChanged.AddListener(toggled => OnModeToggled(toggled, ToolsMode.MapWarnings));

            _buildingAllLevelsMaterialsToggle.onValueChanged.AddListener(toggled => OnScopeToggled(toggled, ToolsMaterialsScope.BuildingAllLevels));
            _buildingCurrentLevelMaterialsToggle.onValueChanged.AddListener(toggled => OnScopeToggled(toggled, ToolsMaterialsScope.BuildingCurrentLevel));
            _roomCurrentLevelMaterialsToggle.onValueChanged.AddListener(toggled => OnScopeToggled(toggled, ToolsMaterialsScope.RoomCurrentLevel));
            _areaAllLevelsMaterialsToggle.onValueChanged.AddListener(toggled => OnScopeToggled(toggled, ToolsMaterialsScope.AreaAllLevels));
            _areaCurrentLevelMaterialsToggle.onValueChanged.AddListener(toggled => OnScopeToggled(toggled, ToolsMaterialsScope.AreaCurrentLevel));

            _calculateMapMaterialsButton.onClick.AddListener(OnCalculateMapMaterialsClicked);
        }

        public void ShowPanel(ToolsMode mode)
        {
            _calculateMaterialsPanelTransform.gameObject.SetActive(mode == ToolsMode.MaterialsCalculator);
            _mapWarningsPanelTransform.gameObject.SetActive(mode == ToolsMode.MapWarnings);
        }

        public void ShowAreaSelection(RectTransform screen, IReadOnlyList<Vector2> segments, Vector2Int dimensions)
        {
            _areaSelection ??= new AreaSelectionOverlay("Materials Area Selection", _areaSelectionBadgePrefab,
                new Color(0.94f, 0.84f, 0.54f, 1f), screen);
            _areaSelection.Show(screen, segments, dimensions);
        }

        public void HideAreaSelection()
        {
            _areaSelection?.Hide();
        }

        private void OnDestroy()
        {
            _areaSelection?.Destroy();
        }

        public void ClearWarnings()
        {
            _warningsList.Clear();
        }

        public void AddWarning(string text)
        {
            _warningsList.Add(text);
        }

        private void OnModeToggled(bool toggledOn, ToolsMode mode)
        {
            if (toggledOn)
            {
                ModeChanged?.Invoke(mode);
            }
        }

        private void OnScopeToggled(bool toggledOn, ToolsMaterialsScope scope)
        {
            if (toggledOn)
            {
                MaterialsScopeChanged?.Invoke(scope);
            }
        }

        private void OnCalculateMapMaterialsClicked()
        {
            MaterialsCalculationRequested?.Invoke();
        }
    }
}

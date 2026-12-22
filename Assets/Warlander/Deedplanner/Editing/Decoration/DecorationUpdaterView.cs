using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using Warlander.Deedplanner.Ui.Widgets;
using Warlander.Deedplanner.Ui.Finishes;

namespace Warlander.Deedplanner.Editing
{
    public class DecorationUpdaterView : MonoBehaviour, IDecorationUpdaterView
    {
        [SerializeField] private UnityTree _decorationsTree;
        [SerializeField] private FinishPanelView _finishPanel;

        public IFinishPanelView FinishPanel => _finishPanel;
        public bool IsEditingText => EventSystem.current?.currentSelectedGameObject?
            .GetComponentInParent<TMP_InputField>()?.isFocused == true;

        [SerializeField] private Toggle _snapToGridToggle;
        [SerializeField] private Toggle _rotationSnappingToggle;
        [SerializeField] private TMP_InputField _rotationSensitivityInput;
        [SerializeField] private GameObject[] _placementControls;
        [SerializeField] private GameObject _areaRemovalPanel;
        [SerializeField] private Toggle _placeModeToggle;
        [SerializeField] private Toggle _areaRemovalModeToggle;
        [SerializeField] private GameObject _placeModeIndicator;
        [SerializeField] private GameObject _areaRemovalModeIndicator;
        [SerializeField] private Toggle _removeTreesToggle;
        [SerializeField] private Toggle _removeBushesToggle;
        [SerializeField] private Toggle _removeOtherObjectsToggle;
        [SerializeField] private TMP_Text _removeTreesLabel;
        [SerializeField] private TMP_Text _removeBushesLabel;
        [SerializeField] private TMP_Text _removeOtherObjectsLabel;
        [SerializeField] private TMP_Text _areaScope;
        [SerializeField] private TMP_Text _areaStatus;
        [SerializeField] private Button _removeObjectsButton;
        [SerializeField] private Button _clearAreaButton;
        [SerializeField] private AreaSelectionBadgeView _areaSelectionBadgePrefab;

        private AreaSelectionOverlay _areaOverlay;

        public event Action<DecorationEntry, string> DecorationSelected;
        public event Action<bool> SnapToGridChanged;
        public event Action<bool> RotationSnappingChanged;
        public event Action<string> RotationSensitivityChanged;
        public event Action<bool> AreaRemovalModeChanged;
        public event Action<DecorationRemovalFilter> AreaRemovalFilterChanged;
        public event Action AreaRemovalRequested;
        public event Action AreaSelectionCleared;

        private void Awake()
        {
            _decorationsTree.ValueChanged += OnDecorationsTreeValueChanged;
            _snapToGridToggle.onValueChanged.AddListener(OnSnapToGridChanged);
            _rotationSnappingToggle.onValueChanged.AddListener(OnRotationSnappingChanged);
            _rotationSensitivityInput.onValueChanged.AddListener(OnRotationSensitivityChanged);
            _placeModeToggle.onValueChanged.AddListener(value => { if (value) AreaRemovalModeChanged?.Invoke(false); });
            _areaRemovalModeToggle.onValueChanged.AddListener(value => { if (value) AreaRemovalModeChanged?.Invoke(true); });
            _removeTreesToggle.onValueChanged.AddListener(OnAreaFilterChanged);
            _removeBushesToggle.onValueChanged.AddListener(OnAreaFilterChanged);
            _removeOtherObjectsToggle.onValueChanged.AddListener(OnAreaFilterChanged);
            _removeObjectsButton.onClick.AddListener(() => AreaRemovalRequested?.Invoke());
            _clearAreaButton.onClick.AddListener(() => AreaSelectionCleared?.Invoke());
            SetAreaRemovalMode(false);
        }

        public void AddDecorationEntry(DecorationEntry entry, Sprite sprite)
        {
            IconUnityListElement iconListElement = (IconUnityListElement) _decorationsTree.Add(entry, entry.Category);
            iconListElement.Sprite = sprite;
        }

        public void SetSnapToGrid(bool value)
        {
            _snapToGridToggle.SetIsOnWithoutNotify(value);
        }

        public void SetRotationSnapping(bool value)
        {
            _rotationSnappingToggle.SetIsOnWithoutNotify(value);
        }

        public void SetRotationSensitivity(string text)
        {
            _rotationSensitivityInput.SetTextWithoutNotify(text);
        }

        public void PushSelection()
        {
            OnDecorationsTreeValueChanged(_decorationsTree.SelectedValue);
        }

        public void SetAreaRemovalMode(bool enabled)
        {
            (enabled ? _areaRemovalModeToggle : _placeModeToggle).SetIsOnWithoutNotify(true);
            _placeModeIndicator.SetActive(!enabled);
            _areaRemovalModeIndicator.SetActive(enabled);
            foreach (GameObject control in _placementControls) control.SetActive(!enabled);
            _areaRemovalPanel.SetActive(enabled);
        }

        public void SetAreaRemovalFilters(DecorationRemovalFilter filter)
        {
            _removeTreesToggle.SetIsOnWithoutNotify((filter & DecorationRemovalFilter.Trees) != 0);
            _removeBushesToggle.SetIsOnWithoutNotify((filter & DecorationRemovalFilter.Bushes) != 0);
            _removeOtherObjectsToggle.SetIsOnWithoutNotify((filter & DecorationRemovalFilter.Other) != 0);
        }

        public void SetAreaRemovalCounts(int? trees, int? bushes, int? other)
        {
            _removeTreesLabel.text = FormatCategory("Trees", trees, _removeTreesToggle.isOn);
            _removeBushesLabel.text = FormatCategory("Bushes", bushes, _removeBushesToggle.isOn);
            _removeOtherObjectsLabel.text = FormatCategory("Other objects", other, _removeOtherObjectsToggle.isOn);
        }

        private static string FormatCategory(string name, int? count, bool selected)
        {
            if (!count.HasValue) return name;
            return !selected && count.Value > 0 ? $"{name} ({count:N0} kept)" : $"{name} ({count:N0})";
        }

        public void ShowAreaRemovalStatus(string scope, string status, bool canRemove, bool canClear)
        {
            _areaScope.text = scope;
            _areaStatus.text = status;
            _removeObjectsButton.interactable = canRemove;
            _clearAreaButton.interactable = canClear;
        }

        public void ShowRemovalArea(RectTransform screen, IReadOnlyList<Vector2> segments, Vector2Int dimensions, string scope)
        {
            _areaOverlay ??= new AreaSelectionOverlay("Object Removal Area", _areaSelectionBadgePrefab,
                new Color(1f, 0.90f, 0.62f), screen, emphasized: true);
            _areaOverlay.Show(screen, segments, dimensions, scope);
        }

        public void HideRemovalArea() => _areaOverlay?.Hide();

        private void OnDestroy() => _areaOverlay?.Destroy();

        private void OnAreaFilterChanged(bool _)
        {
            DecorationRemovalFilter filter = DecorationRemovalFilter.None;
            if (_removeTreesToggle.isOn) filter |= DecorationRemovalFilter.Trees;
            if (_removeBushesToggle.isOn) filter |= DecorationRemovalFilter.Bushes;
            if (_removeOtherObjectsToggle.isOn) filter |= DecorationRemovalFilter.Other;
            AreaRemovalFilterChanged?.Invoke(filter);
        }

        private void OnDecorationsTreeValueChanged(object value)
        {
            if (value is DecorationEntry entry) DecorationSelected?.Invoke(entry, _decorationsTree.SearchText);
        }

        private void OnSnapToGridChanged(bool value)
        {
            SnapToGridChanged?.Invoke(value);
        }

        private void OnRotationSnappingChanged(bool value)
        {
            RotationSnappingChanged?.Invoke(value);
        }

        private void OnRotationSensitivityChanged(string value)
        {
            RotationSensitivityChanged?.Invoke(value);
        }
    }
}

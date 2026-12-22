using System;
using System.Collections.Generic;
using Warlander.Deedplanner.Ui.Finishes;
using UnityEngine;

namespace Warlander.Deedplanner.Editing
{
    [Flags]
    public enum DecorationRemovalFilter
    {
        None = 0,
        Trees = 1,
        Bushes = 2,
        Other = 4,
        Vegetation = Trees | Bushes
    }

    public interface IDecorationUpdaterView
    {
        IFinishPanelView FinishPanel { get; }
        bool IsEditingText { get; }
        event Action<DecorationEntry, string> DecorationSelected;
        event Action<bool> SnapToGridChanged;
        event Action<bool> RotationSnappingChanged;
        event Action<string> RotationSensitivityChanged;
        event Action<bool> AreaRemovalModeChanged;
        event Action<DecorationRemovalFilter> AreaRemovalFilterChanged;
        event Action AreaRemovalRequested;
        event Action AreaSelectionCleared;

        void AddDecorationEntry(DecorationEntry entry, Sprite sprite);
        void SetSnapToGrid(bool value);
        void SetRotationSnapping(bool value);
        void SetRotationSensitivity(string text);
        void PushSelection();
        void SetAreaRemovalMode(bool enabled);
        void SetAreaRemovalFilters(DecorationRemovalFilter filter);
        void SetAreaRemovalCounts(int? trees, int? bushes, int? other);
        void ShowAreaRemovalStatus(string scope, string status, bool canRemove, bool canClear);
        void ShowRemovalArea(RectTransform screen, IReadOnlyList<Vector2> segments, Vector2Int dimensions, string scope);
        void HideRemovalArea();
    }
}

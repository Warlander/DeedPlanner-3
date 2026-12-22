using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Warlander.Deedplanner.Ui.Widgets;

namespace Warlander.Deedplanner.Ui.Finishes
{
    public sealed class FinishNameView : Selectable, IEntryTooltipView
    {
        [SerializeField] private TMP_Text _label;

        public event Action<string> TooltipRequested;

        public void SetText(string text) => _label.SetText(text);

        private void LateUpdate()
        {
            if (_label.isTextTruncated && (IsHighlighted() || currentSelectionState == SelectionState.Selected))
                TooltipRequested?.Invoke(_label.text);
        }
    }
}

using System;
using System.Collections.Generic;
using UnityEngine;
using Warlander.Deedplanner.Domain;

namespace Warlander.Deedplanner.Ui.Finishes
{
    public enum DyeField
    {
        Red, Green, Blue, Hex
    }

    public interface IFinishPanelView
    {
        event Action<int> MaterialChosen;
        event Action<bool> ChannelPressed;
        event Action<Vector2> SaturationValuePicked;
        event Action<float> HuePicked;
        event Action<DyeField, string> FieldEdited;
        event Action<int> RecentPressed;
        event Action UndyedPressed;
        event Action ClosePressed;

        void SetItem(string name, string primary, string secondary, string reason);
        void SetMaterials(string label, IReadOnlyList<FinishChoice> choices, int selected);
        void SetSwatches(Color32? primary, Color32? secondary);
        void SetRecent(int index, Color32? color);
        void OpenPicker(bool secondary, string title);
        void SetPickerColor(Color32? color, Vector3 hsv);
        void ClosePicker();
    }
}

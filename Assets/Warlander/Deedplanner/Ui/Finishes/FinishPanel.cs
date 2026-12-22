using System;
using System.Globalization;
using UnityEngine;
using Warlander.Deedplanner.Domain;

namespace Warlander.Deedplanner.Ui.Finishes
{
    public sealed class FinishPanel : IDisposable
    {
        private readonly IFinishPanelView _view;
        private readonly RecentDyes _recent;
        private string _name;
        private FinishOptions _options = FinishOptions.Fixed;
        private PlacementFinish _finish;
        private bool? _editingSecondary;
        private Vector3 _hsv;
        private bool _colorChanged;

        public event Action<PlacementFinish> Changed;

        public FinishPanel(IFinishPanelView view, RecentDyes recent)
        {
            _view = view;
            _recent = recent;
            _view.MaterialChosen += ChooseMaterial;
            _view.ChannelPressed += ToggleChannel;
            _view.HuePicked += PickHue;
            _view.SaturationValuePicked += PickSaturationValue;
            _view.FieldEdited += EditField;
            _view.RecentPressed += ChooseRecent;
            _view.UndyedPressed += ClearDye;
            _view.ClosePressed += Close;
        }

        public void Show(string name, FinishOptions options, PlacementFinish finish)
        {
            if (_name == name && _options == options && _finish == finish) return;
            Close();
            _name = name;
            _options = options;
            _finish = finish;
            var choices = options.GetChoices();
            string unavailable = choices.Count > 1 ? "Cannot be dyed" : "Fixed finish";
            _view.SetItem(name, options.Primary?.Name, options.Secondary?.Name, options.Reason ?? unavailable);
            int selected = 0;
            for (int i = 0; i < choices.Count; i++)
            {
                if (choices[i].Id == finish.Material) selected = i;
            }
            _view.SetMaterials(options.MaterialLabel ?? "Material", choices, selected);
            _view.SetSwatches(finish.Primary, finish.Secondary);
        }

        public void Close()
        {
            if (!_editingSecondary.HasValue) return;
            if (_colorChanged && CurrentColor.HasValue) _recent.Remember(CurrentColor.Value);
            _editingSecondary = null;
            _view.ClosePicker();
        }

        public void Dispose()
        {
            _view.MaterialChosen -= ChooseMaterial;
            _view.ChannelPressed -= ToggleChannel;
            _view.HuePicked -= PickHue;
            _view.SaturationValuePicked -= PickSaturationValue;
            _view.FieldEdited -= EditField;
            _view.RecentPressed -= ChooseRecent;
            _view.UndyedPressed -= ClearDye;
            _view.ClosePressed -= Close;
        }

        private Color32? CurrentColor => _editingSecondary == true ? _finish.Secondary : _finish.Primary;

        private void ChooseMaterial(int index)
        {
            var choices = _options.GetChoices();
            if (index < 0 || index >= choices.Count) return;
            Close();
            SetFinish(new PlacementFinish(choices[index].Id, _finish.Primary, _finish.Secondary));
        }

        private void ToggleChannel(bool secondary)
        {
            bool alreadyOpen = _editingSecondary == secondary;
            Close();
            DyeChannel channel = secondary ? _options.Secondary : _options.Primary;
            if (alreadyOpen || channel == null) return;

            _editingSecondary = secondary;
            _colorChanged = false;
            _hsv = new Vector3(0, 0, 1);
            if (CurrentColor.HasValue) ReadColor(CurrentColor.Value);
            for (int i = 0; i < RecentDyes.Capacity; i++) _view.SetRecent(i, _recent.Get(i));
            string title = channel.Name;
            if (channel.Grams > 0) title += $" ({DyeChannel.FormatAmount(channel.Grams)})";
            _view.SetPickerColor(CurrentColor, _hsv);
            _view.OpenPicker(secondary, title);
        }

        private void PickHue(float hue)
        {
            if (!CurrentColor.HasValue) _hsv.y = 1;
            _hsv.x = hue;
            SetColor(Color.HSVToRGB(_hsv.x, _hsv.y, _hsv.z));
        }

        private void PickSaturationValue(Vector2 point)
        {
            _hsv.y = point.x;
            _hsv.z = point.y;
            SetColor(Color.HSVToRGB(_hsv.x, point.x, point.y));
        }

        private void ChooseRecent(int index)
        {
            Color32? color = _recent.Get(index);
            if (color.HasValue) PickColor(color.Value);
        }

        private void EditField(DyeField field, string input)
        {
            if (!_editingSecondary.HasValue) return;
            string text = input.Trim();
            if (field == DyeField.Hex)
            {
                if (text.StartsWith("#", StringComparison.Ordinal)) text = text.Substring(1);
                if (text.Length == 6 && uint.TryParse(text, NumberStyles.AllowHexSpecifier,
                        CultureInfo.InvariantCulture, out uint rgb))
                {
                    PickColor(new Color32((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb, 255));
                    return;
                }
            }
            else if (float.TryParse(text, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint,
                         CultureInfo.InvariantCulture, out float component) && float.IsFinite(component))
            {
                Color32 color = CurrentColor ?? new Color32(255, 255, 255, 255);
                color[(int)field] = (byte)Math.Round(Mathf.Clamp(component, 0, 255), MidpointRounding.AwayFromZero);
                PickColor(color);
                return;
            }
            _view.SetPickerColor(CurrentColor, _hsv);
        }

        private void ReadColor(Color32 color)
        {
            Color.RGBToHSV(color, out float hue, out float saturation, out float value);
            if (saturation > 0) _hsv.x = hue;
            _hsv.y = saturation;
            _hsv.z = value;
        }

        private void PickColor(Color32 color)
        {
            ReadColor(color);
            SetColor(color);
        }

        private void ClearDye()
        {
            SetColor(null);
            Close();
        }

        private void SetColor(Color32? color)
        {
            if (!_editingSecondary.HasValue) return;
            _view.SetPickerColor(color, _hsv);
            if (Nullable.Equals(color, CurrentColor)) return;
            _colorChanged = true;
            SetFinish(_editingSecondary.Value
                ? new PlacementFinish(_finish.Material, _finish.Primary, color)
                : new PlacementFinish(_finish.Material, color, _finish.Secondary));
        }

        private void SetFinish(PlacementFinish finish)
        {
            if (_finish == finish) return;
            _finish = finish;
            _view.SetSwatches(finish.Primary, finish.Secondary);
            Changed?.Invoke(finish);
        }
    }
}

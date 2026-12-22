using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Warlander.Deedplanner.Domain;

namespace Warlander.Deedplanner.Ui.Finishes
{
    public sealed class FinishPanelView : MonoBehaviour, IFinishPanelView
    {
        [Serializable]
        private sealed class DyeButton
        {
            [SerializeField] private Button _button;
            [SerializeField] private TMP_Text _label;
            [SerializeField] private Image _fill;
            [SerializeField] private GameObject _slash;

            public void OnPress(Action press) => _button.onClick.AddListener(() => press());

            public void SetLabel(string label)
            {
                _button.gameObject.SetActive(label != null);
                _label.text = label;
            }

            public void SetColor(Color32? color)
            {
                _fill.color = color ?? new Color32(250, 238, 203, 255);
                _slash.SetActive(!color.HasValue);
            }

            public void Highlight(bool active) => _button.image.color = active ? ActiveTint : Color.white;
        }

        private static readonly Color ActiveTint = new Color(1f, 0.84f, 0.61f);

        [SerializeField] private RectTransform _tree;
        [SerializeField] private FinishNameView _name;
        [SerializeField] private TMP_Text _reason;
        [SerializeField] private TMP_Text _materialLabel;
        [SerializeField] private TMP_Dropdown _material;
        [SerializeField] private Sprite _sample;
        [SerializeField] private DyeButton _primary;
        [SerializeField] private DyeButton _secondary;

        [SerializeField] private ScrollRect _picker;
        [SerializeField] private TMP_Text _title;
        [SerializeField] private Button _done;
        [SerializeField] private Button _undyed;
        [SerializeField] private DyeSpectrumView _hue;
        [SerializeField] private DyeSpectrumView _saturationValue;
        [SerializeField] private TMP_InputField _red;
        [SerializeField] private TMP_InputField _green;
        [SerializeField] private TMP_InputField _blue;
        [SerializeField] private TMP_InputField _hex;
        [SerializeField] private GameObject _recentRow;
        [SerializeField] private Button[] _recent;

        public event Action<int> MaterialChosen;
        public event Action<bool> ChannelPressed;
        public event Action<Vector2> SaturationValuePicked;
        public event Action<float> HuePicked;
        public event Action<DyeField, string> FieldEdited;
        public event Action<int> RecentPressed;
        public event Action UndyedPressed;
        public event Action ClosePressed;

        private void Awake()
        {
            if (_material) _material.onValueChanged.AddListener(index => MaterialChosen?.Invoke(index));
            _primary.OnPress(() => ChannelPressed?.Invoke(false));
            _secondary.OnPress(() => ChannelPressed?.Invoke(true));
            _hue.Picked += point => HuePicked?.Invoke(1 - point.y);
            _saturationValue.Picked += point => SaturationValuePicked?.Invoke(point);
            _done.onClick.AddListener(() => ClosePressed?.Invoke());
            _undyed.onClick.AddListener(() => UndyedPressed?.Invoke());
            BindField(_red, DyeField.Red);
            BindField(_green, DyeField.Green);
            BindField(_blue, DyeField.Blue);
            BindField(_hex, DyeField.Hex);
            for (int i = 0; i < _recent.Length; i++)
            {
                int index = i;
                _recent[i].onClick.AddListener(() => RecentPressed?.Invoke(index));
            }
        }

        private void BindField(TMP_InputField input, DyeField field)
        {
            bool edited = false;
            input.onValueChanged.AddListener(_ => edited = true);
            input.onEndEdit.AddListener(text =>
            {
                if (edited && !input.wasCanceled) FieldEdited?.Invoke(field, text);
                edited = false;
            });
        }

        public void SetItem(string name, string primary, string secondary, string reason)
        {
            _name.SetText(name);
            _primary.SetLabel(primary);
            _secondary.SetLabel(secondary);
            _reason.text = reason;
            _reason.gameObject.SetActive(primary == null && secondary == null);
        }

        public void SetMaterials(string label, IReadOnlyList<FinishChoice> choices, int selected)
        {
            if (!_material) return;
            _materialLabel.text = label;
            _material.ClearOptions();
            _material.interactable = choices.Count > 1;
            if (choices.Count == 0) _material.options.Add(new TMP_Dropdown.OptionData("Fixed"));
            foreach (FinishChoice choice in choices)
            {
                _material.options.Add(choice.Swatch.HasValue
                    ? new TMP_Dropdown.OptionData(choice.Name, _sample, choice.Swatch.Value)
                    : new TMP_Dropdown.OptionData(choice.Name));
            }
            _material.SetValueWithoutNotify(selected);
            _material.RefreshShownValue();
        }

        public void SetSwatches(Color32? primary, Color32? secondary)
        {
            _primary.SetColor(primary);
            _secondary.SetColor(secondary);
        }

        public void SetRecent(int index, Color32? color)
        {
            if (index == 0) _recentRow.SetActive(color.HasValue);
            Button button = _recent[index];
            button.gameObject.SetActive(color.HasValue);
            if (color.HasValue) button.image.color = color.Value;
        }

        public void OpenPicker(bool secondary, string title)
        {
            _primary.Highlight(!secondary);
            _secondary.Highlight(secondary);
            _title.text = title;
            _picker.gameObject.SetActive(true);
            LayoutRebuilder.ForceRebuildLayoutImmediate(_picker.content);
            SizePicker();
            _picker.StopMovement();
            _picker.verticalNormalizedPosition = 1;
        }

        public void SetPickerColor(Color32? color, Vector3 hsv)
        {
            _hue.SetCursor(hsv);
            _saturationValue.SetCursor(hsv);
            _red.SetTextWithoutNotify(color?.r.ToString() ?? "");
            _green.SetTextWithoutNotify(color?.g.ToString() ?? "");
            _blue.SetTextWithoutNotify(color?.b.ToString() ?? "");
            _hex.SetTextWithoutNotify(color.HasValue ? ColorUtility.ToHtmlStringRGB(color.Value) : "");
            _undyed.image.color = color.HasValue ? Color.white : ActiveTint;
        }

        public void ClosePicker()
        {
            _primary.Highlight(false);
            _secondary.Highlight(false);
            _picker.gameObject.SetActive(false);
        }

        private void LateUpdate()
        {
            if (!_picker.gameObject.activeSelf) return;
            if (_material && _material.IsExpanded) ClosePressed?.Invoke();
            else SizePicker();
        }

        private void SizePicker()
        {
            RectTransform panel = (RectTransform)_picker.transform;
            float height = Mathf.Min(_picker.content.rect.height - _picker.viewport.sizeDelta.y,
                Mathf.Max(140, _tree.rect.height));
            if (!Mathf.Approximately(panel.rect.height, height))
                panel.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, height);
        }

        private void OnDisable()
        {
            if (_picker.gameObject.activeSelf) ClosePressed?.Invoke();
        }
    }
}

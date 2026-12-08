using Warlander.Deedplanner.Ui.Widgets;
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using Warlander.Deedplanner.Bridges;
using Warlander.UI.Utils;
using VContainer;
using VContainer.Unity;

namespace Warlander.Deedplanner.Bridges.Widgets
{
    public class BridgeSegmentContainer : MonoBehaviour, IBridgeSegmentBarView
    {
        private static readonly Color ValidArrowColor = Color.white;
        private static readonly Color InvalidArrowColor = Color.red;

        [Inject] private IObjectResolver _resolver;

        [SerializeField] private BridgeSegmentItem _bridgeSegmentPrefab;
        [SerializeField] private PivotAnimator _pivotAnimator;
        [SerializeField] private HorizontalLayoutGroup _segmentLayout;
        [SerializeField] private RectTransform _viewport;
        [SerializeField] private Image _bridgeStartImage;
        [SerializeField] private Image _bridgeEndImage;
        [SerializeField] private Toggle _supportsModeToggle;
        [SerializeField] private Toggle _pavingModeToggle;

        [SerializeField] private Sprite _incorrectSectionSprite;
        [SerializeField] private Sprite _northSprite;
        [SerializeField] private Sprite _southSprite;
        [SerializeField] private Sprite _westSprite;
        [SerializeField] private Sprite _eastSprite;

        public event Action<int> SegmentClicked;
        public event Action<int> SegmentHovered;
        public event Action<bool> PavingModeChanged;
        public event Action<int> PavingSelected;

        private readonly List<BridgeSegmentItem> _bridgeSegments = new List<BridgeSegmentItem>();
        private readonly Dictionary<BridgePavementData, Sprite> _pavingSprites =
            new Dictionary<BridgePavementData, Sprite>();
        private int _hoveredSegment = -1;

        private float _lastViewportWidth;

        private int _paletteSelectedIndex;

        private void Awake()
        {
            _bridgeSegmentPrefab.gameObject.SetActive(false);

            _supportsModeToggle.onValueChanged.AddListener(OnModeToggleChanged);
            _pavingModeToggle.onValueChanged.AddListener(OnModeToggleChanged);
        }

        // Resolved centrally each frame: per-item enter/exit events can arrive in any
        // order within one frame on fast moves, letting a stale exit clear a fresh hover.
        private void Update()
        {
            int hovered = -1;
            for (int i = 0; i < _bridgeSegments.Count; i++)
            {
                if (_bridgeSegments[i].IsPointerOver)
                {
                    hovered = i;
                    break;
                }
            }

            if (hovered != _hoveredSegment)
            {
                _hoveredSegment = hovered;
                SegmentHovered?.Invoke(hovered);
            }

            if (!Mathf.Approximately(_viewport.rect.width, _lastViewportWidth))
            {
                ResizeSegments();
            }
        }

        private void OnModeToggleChanged(bool isOn)
        {
            if (isOn)
            {
                PavingModeChanged?.Invoke(_pavingModeToggle.isOn);
            }
        }

        public void ShowBridge(Bridge bridge, bool editable, string tooltipSuffix)
        {
            _pivotAnimator.SetShown(bridge != null);

            if (bridge == null)
            {
                return;
            }

            SetArrowsVisible(true);
            SetInvalidState(false);
            SetupOrientationArrows(bridge);
            CleanUpSegments();

            for (int i = 0; i < bridge.SegmentPartCount; i++)
            {
                BridgeSegmentItem item = CreateItem(i, true);
                item.Set(bridge.GetSegmentPart(i), tooltipSuffix);
                item.SetClickable(editable);
            }

            _bridgeEndImage.transform.SetAsLastSibling();
            ResizeSegments();
        }

        public void ShowPreview(Bridge bridge, BridgePartType?[] previewSegments, string incorrectTooltip)
        {
            if (bridge == null)
            {
                return;
            }

            SetArrowsVisible(true);
            SetupOrientationArrows(bridge);
            CleanUpSegments();

            int count = Mathf.Min(bridge.SegmentPartCount, previewSegments.Length);
            for (int i = 0; i < count; i++)
            {
                BridgeSegmentItem item = CreateItem(i, true);
                if (previewSegments[i].HasValue)
                {
                    item.SetPreview(bridge.Data.GetUISpriteForPart(previewSegments[i].Value), previewSegments[i].Value);
                }
                else
                {
                    item.SetIncorrect(_incorrectSectionSprite, incorrectTooltip);
                }
                item.SetClickable(true);
            }

            _bridgeEndImage.transform.SetAsLastSibling();
            ResizeSegments();
        }

        public void ShowPavingPalette(BridgePavementData[] choices, int selectedIndex)
        {
            _pivotAnimator.SetShown(true);
            SetArrowsVisible(false);
            SetInvalidState(false);
            CleanUpSegments();

            for (int i = 0; i < choices.Length; i++)
            {
                BridgeSegmentItem item = CreateItem(i, false);
                BridgePavementData choice = choices[i];
                if (choice == null)
                {
                    item.SetPaletteEntry(_incorrectSectionSprite, "no paving");
                }
                else if (_pavingSprites.TryGetValue(choice, out Sprite sprite) && sprite)
                {
                    item.SetPaletteEntry(sprite, choice.Name);
                }
                else
                {
                    item.SetPaletteEntry(null, choice.Name);
                    LoadPaletteSpriteAsync(i, item, choice);
                }
                item.SetClickable(true);
            }

            SetPavingSelection(selectedIndex);
        }

        public void SetPavingSelection(int index)
        {
            _paletteSelectedIndex = index;
            for (int i = 0; i < _bridgeSegments.Count; i++)
            {
                _bridgeSegments[i].SetSelected(i == index);
            }
        }

        public void SetInvalidState(bool invalid)
        {
            Color color = invalid ? InvalidArrowColor : ValidArrowColor;
            _bridgeStartImage.color = color;
            _bridgeEndImage.color = color;
        }

        public void SetPavingMode(bool pavingMode)
        {
            _supportsModeToggle.SetIsOnWithoutNotify(!pavingMode);
            _pavingModeToggle.SetIsOnWithoutNotify(pavingMode);
        }

        public void SetSupportsModeAvailable(bool available)
        {
            _supportsModeToggle.gameObject.SetActive(available);
        }

        private void SetArrowsVisible(bool visible)
        {
            _bridgeStartImage.gameObject.SetActive(visible);
            _bridgeEndImage.gameObject.SetActive(visible);
        }

        private async void LoadPaletteSpriteAsync(int index, BridgeSegmentItem item, BridgePavementData pavement)
        {
            Sprite sprite = await pavement.Tex.LoadOrGetSpriteAsync();
            if (!sprite || !item)
            {
                return;
            }

            _pavingSprites[pavement] = sprite;
            item.SetPaletteEntry(sprite, pavement.Name);
            item.SetSelected(index == _paletteSelectedIndex);
        }

        private void ResizeSegments()
        {
            _lastViewportWidth = _viewport.rect.width;
            int count = _bridgeSegments.Count;
            if (count == 0 || !_bridgeStartImage.gameObject.activeSelf)
            {
                return;
            }

            float fixedWidth = _segmentLayout.padding.horizontal + _segmentLayout.spacing * (count + 1)
                + _bridgeStartImage.rectTransform.rect.width + _bridgeEndImage.rectTransform.rect.width;
            float normalSize = ((RectTransform)_bridgeSegmentPrefab.transform).sizeDelta.x;
            float size = Mathf.Clamp((_lastViewportWidth - fixedWidth) / count, 0f, normalSize);
            Vector2 dimensions = Vector2.one * size;
            foreach (BridgeSegmentItem item in _bridgeSegments)
            {
                ((RectTransform)item.transform).sizeDelta = dimensions;
            }

            LayoutRebuilder.MarkLayoutForRebuild((RectTransform)_segmentLayout.transform);
        }

        private BridgeSegmentItem CreateItem(int index, bool segmentEvents)
        {
            BridgeSegmentItem item = _resolver.Instantiate<BridgeSegmentItem>(_bridgeSegmentPrefab, _segmentLayout.transform);
            item.gameObject.SetActive(true);

            int capturedIndex = index;
            if (segmentEvents)
            {
                item.Clicked += () => SegmentClicked?.Invoke(capturedIndex);
            }
            else
            {
                item.Clicked += () => PavingSelected?.Invoke(capturedIndex);
            }
            _bridgeSegments.Add(item);
            return item;
        }

        private void SetupOrientationArrows(Bridge bridge)
        {
            if (bridge.IsLongitudinal())
            {
                _bridgeStartImage.sprite = _southSprite;
                _bridgeEndImage.sprite = _northSprite;
            }
            else
            {
                _bridgeStartImage.sprite = _westSprite;
                _bridgeEndImage.sprite = _eastSprite;
            }
        }

        private void CleanUpSegments()
        {
            foreach (BridgeSegmentItem bridgeSegmentItem in _bridgeSegments)
            {
                Destroy(bridgeSegmentItem.gameObject);
            }

            _bridgeSegments.Clear();
        }
    }
}

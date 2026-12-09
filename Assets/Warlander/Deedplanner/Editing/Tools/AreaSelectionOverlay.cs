using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace Warlander.Deedplanner.Editing
{
    internal sealed class AreaSelectionOverlay
    {
        private readonly RectTransform _root;
        private readonly AreaSelectionOutline _outline;
        private readonly AreaSelectionBadgeView _badge;

        public AreaSelectionOverlay(string name, AreaSelectionBadgeView badgePrefab, Color color, RectTransform screen,
            bool emphasized = false)
        {
            _root = new GameObject(name, typeof(RectTransform), typeof(RectMask2D)).GetComponent<RectTransform>();
            _root.anchorMin = Vector2.zero;
            _root.anchorMax = Vector2.one;
            _root.SetParent(screen, false);
            _root.offsetMin = Vector2.zero;
            _root.offsetMax = Vector2.zero;
            _outline = new GameObject("Outline", typeof(RectTransform), typeof(CanvasRenderer),
                typeof(AreaSelectionOutline)).GetComponent<AreaSelectionOutline>();
            _outline.transform.SetParent(_root, false);
            _outline.rectTransform.anchorMin = Vector2.zero;
            _outline.rectTransform.anchorMax = Vector2.one;
            _outline.rectTransform.offsetMin = Vector2.zero;
            _outline.rectTransform.offsetMax = Vector2.zero;
            _outline.color = color;
            _outline.Emphasized = emphasized;
            _outline.raycastTarget = false;
            _badge = Object.Instantiate(badgePrefab, _root);
        }

        public void Show(RectTransform screen, IReadOnlyList<Vector2> segments, Vector2Int dimensions, string scope = null)
        {
            if (_root.parent != screen) _root.SetParent(screen, false);
            _root.gameObject.layer = screen.gameObject.layer;
            _outline.gameObject.layer = screen.gameObject.layer;
            _root.gameObject.SetActive(true);
            _outline.SetSegments(segments);
            Vector2 min = new Vector2(float.PositiveInfinity, float.PositiveInfinity);
            Vector2 max = new Vector2(float.NegativeInfinity, float.NegativeInfinity);
            for (int i = 0; i < segments.Count; i++)
            {
                min = Vector2.Min(min, segments[i]);
                max = Vector2.Max(max, segments[i]);
            }
            Rect selection = Rect.MinMaxRect(min.x, min.y, max.x, max.y);
            bool visible = segments.Count > 0 && selection.Overlaps(screen.rect);
            _badge.gameObject.SetActive(visible);
            if (visible) _badge.ShowDimensions(dimensions, selection, screen.rect, scope);
        }

        public void Hide()
        {
            if (_root) _root.gameObject.SetActive(false);
        }

        public void Destroy()
        {
            if (_root) Object.Destroy(_root.gameObject);
        }
    }
}

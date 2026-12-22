using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Warlander.Deedplanner.Ui.Finishes
{
    public sealed class DyeSpectrumView : MaskableGraphic, IPointerDownHandler, IDragHandler,
        IInitializePotentialDragHandler
    {
        [SerializeField] private bool _hueStrip;
        private Vector3 _hsv;

        public event Action<Vector2> Picked;

        public void SetCursor(Vector3 hsv)
        {
            if (_hsv == hsv) return;
            _hsv = hsv;
            SetVerticesDirty();
        }

        public void OnInitializePotentialDrag(PointerEventData eventData) => eventData.useDragThreshold = false;
        public void OnPointerDown(PointerEventData eventData) => Pick(eventData);
        public void OnDrag(PointerEventData eventData) => Pick(eventData);

        private void Pick(PointerEventData eventData)
        {
            if (eventData.button != PointerEventData.InputButton.Left) return;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(rectTransform, eventData.position,
                    eventData.pressEventCamera, out Vector2 position)) return;
            Picked?.Invoke(Rect.PointToNormalized(rectTransform.rect, position));
        }

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            Rect area = rectTransform.rect;
            if (_hueStrip)
            {
                for (int i = 0; i < 6; i++)
                {
                    Color start = Color.HSVToRGB(i / 6f, 1, 1);
                    Color end = Color.HSVToRGB((i + 1) / 6f, 1, 1);
                    var band = new Rect(area.x, area.yMax - area.height * (i + 1) / 6, area.width, area.height / 6);
                    Quad(mesh, band, end, start, start, end);
                }

                float y = area.yMax - area.height * _hsv.x;
                Fill(mesh, new Rect(area.x - 3, y - 3, area.width + 6, 6), Color.black);
                Fill(mesh, new Rect(area.x - 2, y - 1.5f, area.width + 4, 3), Color.white);
            }
            else
            {
                Color hue = Color.HSVToRGB(_hsv.x, 1, 1);
                Quad(mesh, area, Color.white, Color.white, hue, hue);
                Quad(mesh, area, Color.black, Color.clear, Color.clear, Color.black);
                Vector2 center = Rect.NormalizedToPoint(area, new Vector2(_hsv.y, _hsv.z));
                Ring(mesh, center, 8, 4, Color.black);
                Ring(mesh, center, 7, 5, Color.white);
            }
        }

        private static void Ring(VertexHelper mesh, Vector2 center, float outer, float inner, Color color)
        {
            int start = mesh.currentVertCount;
            const int segments = 24;
            for (int i = 0; i < segments; i++)
            {
                float angle = 2 * Mathf.PI * i / segments;
                var direction = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
                mesh.AddVert(center + direction * outer, color, Vector2.zero);
                mesh.AddVert(center + direction * inner, color, Vector2.zero);
            }

            for (int i = 0; i < segments; i++)
            {
                int first = start + i * 2;
                int next = start + (i + 1) % segments * 2;
                mesh.AddTriangle(first, first + 1, next + 1);
                mesh.AddTriangle(next + 1, next, first);
            }
        }

        private static void Fill(VertexHelper mesh, Rect rect, Color color) =>
            Quad(mesh, rect, color, color, color, color);

        private static void Quad(VertexHelper mesh, Rect rect, Color bottomLeft, Color topLeft,
            Color topRight, Color bottomRight)
        {
            int start = mesh.currentVertCount;
            mesh.AddVert(rect.min, bottomLeft, Vector2.zero);
            mesh.AddVert(new Vector2(rect.xMin, rect.yMax), topLeft, Vector2.zero);
            mesh.AddVert(rect.max, topRight, Vector2.zero);
            mesh.AddVert(new Vector2(rect.xMax, rect.yMin), bottomRight, Vector2.zero);
            mesh.AddTriangle(start, start + 1, start + 2);
            mesh.AddTriangle(start + 2, start + 3, start);
        }
    }
}

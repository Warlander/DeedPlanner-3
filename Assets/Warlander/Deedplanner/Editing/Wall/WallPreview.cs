using UnityEngine;
using Warlander.Deedplanner.Domain;
using Warlander.Deedplanner.Domain.Entities.Walls;
using Warlander.Deedplanner.Rendering;
using Warlander.Deedplanner.Rendering.Assets;

namespace Warlander.Deedplanner.Editing
{
    internal sealed class WallPreview
    {
        private readonly PlacementPreview _preview;
        private ModelHandle _model;
        private GameObject _ghost;
        private PlacementFinish _finish;
        private bool _bottom;
        private int _slope;
        private int _request;

        public WallPreview(PlacementPreview preview)
        {
            _preview = preview;
        }

        public void Show(WallData data, PlacementFinish finish, WallSpan span, bool horizontal, bool reversed)
        {
            ModelHandle model = span.Bottom ? data.BottomModel : data.NormalModel;
            int slope = WallSpan.ModelSlope(span.Slope, reversed);
            if (_model != null && (_model != model || _finish != finish || _slope != slope || _bottom != span.Bottom))
                Clear();
            if (!_ghost && model.CanRetryPreview)
                Request(data, model, finish, slope, span.Bottom);
            if (!_ghost) return;

            Quaternion rotation = Quaternion.Euler(0, horizontal ? 180 : 90, 0);
            Vector3 offset = WallSpan.ModelOffset(span.Slope, reversed);
            _ghost.transform.SetPositionAndRotation(span.Position + rotation * offset,
                reversed ? rotation * Quaternion.Euler(0, 180, 0) : rotation);
            _preview.Show(_ghost);
        }

        private void Request(WallData data, ModelHandle model, PlacementFinish finish, int slope, bool bottom)
        {
            _model = model;
            _finish = finish;
            _slope = slope;
            _bottom = bottom;
            int request = _request;
            model.CreatePreview(_preview.Material, _slope, ghost =>
            {
                ghost.SetActive(false);
                if (request != _request)
                {
                    Object.Destroy(ghost);
                    return;
                }
                data.Finish.Apply(ghost, finish, bottom);
                var block = new MaterialPropertyBlock();
                foreach (Renderer renderer in ghost.GetComponentsInChildren<Renderer>(true))
                {
                    renderer.GetPropertyBlock(block);
                    block.SetColor(ShaderPropertyIds.BaseColor, new Color(1f, 1f, 1f, 0.72f));
                    renderer.SetPropertyBlock(block);
                }
                _ghost = ghost;
            });
        }

        public void Hide() => _preview.Hide();

        public void Clear()
        {
            _request++;
            _model = null;
            if (_ghost)
            {
                _ghost.SetActive(false);
                Object.Destroy(_ghost);
            }
            _ghost = null;
        }
    }
}

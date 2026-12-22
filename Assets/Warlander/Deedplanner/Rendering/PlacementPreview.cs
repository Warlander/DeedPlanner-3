using UnityEngine;
using Warlander.Deedplanner.Rendering.Assets;

namespace Warlander.Deedplanner.Rendering
{
    public sealed class PlacementPreview
    {
        private readonly ISharedMaterials _materials;
        private GameObject _visible;
        private bool _suspended;

        public PlacementPreview(ISharedMaterials materials)
        {
            _materials = materials;
        }

        public Material Material => _materials.GhostMaterial;

        public bool Suspended
        {
            get => _suspended;
            set
            {
                _suspended = value;
                if (_visible) _visible.SetActive(!value);
            }
        }

        public void Show(GameObject model)
        {
            if (_visible == model) return;
            Hide();
            _visible = model;
            model.SetActive(!_suspended);
        }

        public void Hide()
        {
            if (_visible) _visible.SetActive(false);
            _visible = null;
        }
    }
}

using Warlander.Deedplanner.Domain;
using Warlander.Deedplanner.Editing;
using Warlander.Deedplanner.Persistence;
using System;
using System.Collections.Generic;
using VContainer.Unity;

namespace Warlander.Deedplanner.Bridges.Widgets
{
    public class BridgeCreationPresenter : IInitializable, IDisposable
    {
        private readonly IBridgeCreationView _view;
        private readonly BridgesUpdater _bridgesUpdater;
        private readonly MapHandler _mapHandler;
        private readonly IDataCatalog _dataCatalog;
        private readonly IMapEditFacade _mapEditFacade;

        private BridgeSpan _span;
        private string _lastMaterial;
        private string _lastType;
        private int _hiddenMaterials;

        public BridgeCreationPresenter(IBridgeCreationView view, BridgesUpdater bridgesUpdater,
            MapHandler mapHandler, IDataCatalog dataCatalog, IMapEditFacade mapEditFacade)
        {
            _view = view;
            _bridgesUpdater = bridgesUpdater;
            _mapHandler = mapHandler;
            _dataCatalog = dataCatalog;
            _mapEditFacade = mapEditFacade;
        }

        public void Initialize()
        {
            _view.SelectedMaterialChanged += OnSelectedMaterialChanged;
            _view.SelectedTypeChanged += OnSelectedTypeChanged;
            _view.PlaceClicked += OnPlaceClicked;
            _view.CancelClicked += OnCancelClicked;
            _view.BecameActive += OnViewBecameActive;
            _view.BecameInactive += OnViewBecameInactive;
            _bridgesUpdater.TileSelectionChanged += OnTileSelectionChanged;

            OnTileSelectionChanged(_bridgesUpdater.SelectedSpan);
            RefreshActionVisibility();
        }

        public void Dispose()
        {
            _view.SelectedMaterialChanged -= OnSelectedMaterialChanged;
            _view.SelectedTypeChanged -= OnSelectedTypeChanged;
            _view.PlaceClicked -= OnPlaceClicked;
            _view.CancelClicked -= OnCancelClicked;
            _view.BecameActive -= OnViewBecameActive;
            _view.BecameInactive -= OnViewBecameInactive;
            _bridgesUpdater.TileSelectionChanged -= OnTileSelectionChanged;
        }

        private void OnTileSelectionChanged(BridgeSpan span)
        {
            bool turned = span != null && _span != null && span.First == _span.First && span.Second == _span.Second;
            _span = span;
            if (span == null)
            {
                _view.SetMaterials(new List<BridgeData>());
                _view.SetTypes(new List<BridgeType>(), false);
                _view.SetExtraArguments(new List<int>(), false);
                _view.SetMessage(string.Empty);
            }
            else if (!turned)
            {
                IReadOnlyList<BridgeData> materials = BuildMaterials(span.Width);
                _view.SetMaterials(materials, GetMaterialIndex(materials, _lastMaterial));
            }

            RefreshMessage();
            RefreshActionVisibility();
        }

        private void OnSelectedMaterialChanged(BridgeData material)
        {
            if (material != null)
            {
                _lastMaterial = material.Name;
            }

            if (_span == null)
            {
                _view.SetTypes(new List<BridgeType>(), false);
                return;
            }

            IReadOnlyList<BridgeType> types = BuildTypes(material, _span.Length);
            int typeIndex = GetTypeIndex(types, _lastType);
            _view.SetTypes(types, types.Count > 1, typeIndex);

            RefreshMessage();
            RefreshActionVisibility();
        }

        private void OnSelectedTypeChanged(BridgeType? type)
        {
            if (type.HasValue)
            {
                _lastType = type.Value.ToString();
                int[] extraArguments = Bridge.GetTypeForBridge(type.Value).ExtraArguments;
                _view.SetExtraArguments(extraArguments, extraArguments.Length > 1);
            }
            else
            {
                _view.SetExtraArguments(new List<int>(), false);
            }

            RefreshMessage();
            RefreshActionVisibility();
        }

        private void OnPlaceClicked()
        {
            BridgeData material = _view.SelectedMaterial;
            BridgeType? type = _view.SelectedType;

            if (material == null || type == null)
            {
                return;
            }

            if (!BridgeSpanValidator.Validate(_mapHandler.Map, _span, out _))
            {
                RefreshMessage();
                RefreshActionVisibility();
                return;
            }

            int extraArgument = _view.SelectedExtraArgument;
            string segments = BridgeDefaults.GetDefaultSegments(type.Value, material, _span.Length);
            var request = new BridgePlacementRequest(_span, material, type.Value, extraArgument, segments);
            Bridge bridge = _mapEditFacade.PlaceBridge(request);
            _bridgesUpdater.ClearTileSelection();
            if (bridge != null)
            {
                _bridgesUpdater.SelectBridge(bridge);
            }
        }

        private void OnCancelClicked()
        {
            _bridgesUpdater.ClearTileSelection();
        }

        private void OnViewBecameActive()
        {
            RefreshActionVisibility();
        }

        private void OnViewBecameInactive()
        {
            _view.SetPlaceButtonVisible(false);
            _view.SetCancelButtonVisible(false);
        }

        private void RefreshMessage()
        {
            if (_span == null)
            {
                return;
            }

            string size = $"{_span.Length} long, {_span.Width} wide.";
            if (_view.SelectedMaterial == null)
            {
                _view.SetMessage($"{size} No bridge material supports this width.");
                return;
            }

            bool valid = BridgeSpanValidator.Validate(_mapHandler.Map, _span, out string error);
            string message;
            if (_span.CanTurn)
            {
                string direction = _span.Vertical ? "North-south" : "East-west";
                message = $"{direction}, {size}\nClick the center tile to turn the bridge.";
                if (!valid) message += $"\n{error}";
            }
            else
            {
                message = $"Span: {size} " + (valid ? "Select a bridge material and type, then click Place." : error);
            }

            if (_hiddenMaterials > 0)
            {
                message += _span.CanTurn ? "\nOnly materials that fit are shown."
                    : " Some materials are hidden - they cannot span a bridge this wide.";
            }

            _view.SetMessage(message);
        }

        private void RefreshActionVisibility()
        {
            if (!_view.IsActive)
            {
                _view.SetPlaceButtonVisible(false);
                _view.SetCancelButtonVisible(false);
                return;
            }

            _view.SetCancelButtonVisible(true);

            bool placeVisible = _span != null && _view.SelectedMaterial != null && _view.SelectedType != null
                && BridgeSpanValidator.Validate(_mapHandler.Map, _span, out _);
            _view.SetPlaceButtonVisible(placeVisible);
        }

        private IReadOnlyList<BridgeData> BuildMaterials(int bridgeWidth)
        {
            List<BridgeData> materials = new List<BridgeData>();
            foreach (BridgeData data in _dataCatalog.GetAllBridges())
            {
                if (data.MaxWidth >= bridgeWidth)
                {
                    materials.Add(data);
                }
            }

            _hiddenMaterials = _dataCatalog.GetAllBridges().Count - materials.Count;
            return materials;
        }

        private IReadOnlyList<BridgeType> BuildTypes(BridgeData material, int bridgeLength)
        {
            List<BridgeType> types = new List<BridgeType>();
            foreach (BridgeType type in Enum.GetValues(typeof(BridgeType)))
            {
                if (!material.IsTypeAllowed(type))
                {
                    continue;
                }

                if (type == BridgeType.Arched && bridgeLength < 2)
                {
                    continue;
                }

                types.Add(type);
            }

            return types;
        }

        private int GetMaterialIndex(IReadOnlyList<BridgeData> materials, string lastMaterial)
        {
            if (string.IsNullOrEmpty(lastMaterial))
            {
                return 0;
            }

            for (int i = 0; i < materials.Count; i++)
            {
                if (materials[i].Name == lastMaterial)
                {
                    return i;
                }
            }

            return 0;
        }

        private int GetTypeIndex(IReadOnlyList<BridgeType> types, string lastType)
        {
            if (string.IsNullOrEmpty(lastType) || !Enum.TryParse(lastType, out BridgeType type))
            {
                return 0;
            }

            for (int i = 0; i < types.Count; i++)
            {
                if (types[i] == type)
                {
                    return i;
                }
            }

            return 0;
        }
    }
}

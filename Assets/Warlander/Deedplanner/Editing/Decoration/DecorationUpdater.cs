using Warlander.Deedplanner.Persistence;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using Warlander.Deedplanner.Domain;
using Warlander.Deedplanner.Domain.Entities.Decorations;
using Warlander.Deedplanner.Docks;
using Warlander.Deedplanner.Domain.Entities.Floors;
using Warlander.Deedplanner.Domain.Entities.Grounds;
using Warlander.Deedplanner.Rendering.Assets;
using Warlander.Deedplanner.Inputs;
using Warlander.Deedplanner.Rendering.Outline;
using Warlander.Deedplanner.Cameras;
using Warlander.Deedplanner.Logging;
using Warlander.Deedplanner.Settings;
using Warlander.Deedplanner.Rendering;
using Warlander.Deedplanner.Ui.Finishes;

namespace Warlander.Deedplanner.Editing
{
    public partial class DecorationUpdater : IUpdater, System.IDisposable
    {
        public static readonly LogCategory Category = new LogCategory("Decorations");

        private static readonly Color AllowedGhostColor = new Color(1f, 1f, 1f, 0.74f);
        private static readonly Color DisabledGhostColor = new Color(1f, 0f, 0f, 0.5882353f);
        private const float CornerSnapDistance = 0.25f;

        private readonly IDecorationUpdaterView _view;
        private readonly EditingSettings _settings;
        private readonly CameraCoordinator _cameraCoordinator;
        private readonly DPInput _input;
        private readonly MapHandler _mapHandler;
        private readonly IOutlineCoordinator _outlineCoordinator;
        private readonly ISharedMaterials _sharedMaterials;
        private readonly TabContext _tabContext;
        private readonly ICategoryLogger _logger;
        private readonly PreviewAtlasCatalog _previewAtlasCatalog;
        private readonly IDataCatalog _dataCatalog;
        private readonly IMapEditFacade _mapEditFacade;
        private readonly PlacementPreview _preview;
        private readonly RecentDyes _recentDyes;
        private readonly DecorationSelection _selection = new DecorationSelection();
        private FinishPanel _finishPanel;

        public Tab TargetTab => Tab.Objects;

        private DecorationData _selectedDecoration;
        private DecorationData _lastGhostData;
        private PlacementFinish _lastGhostFinish;
        private DecorationData _pressedData;
        private PlacementFinish _pressedFinish;
        private int _pressedFloor;
        private int _previewRequest;
        private string _rotationSensitivity;
        private bool _rotationSnapping;
        private GameObject _ghostObject;
        private Light _ghostLight;

        private MaterialPropertyBlock _previewBlock;
        private bool? _previewAllowed;

        private Vector3 _position;
        private float _rotation;
        private bool _placingDecoration = false;
        private Tile _targetedTile;
        private readonly List<Decoration> _outlined = new List<Decoration>();
        private readonly List<Decoration> _onTarget = new List<Decoration>();
        private Vector2 _dragStartPos;

        private bool _isScrollRotate = false;

        public DecorationUpdater(IDecorationUpdaterView view, EditingSettings settings, CameraCoordinator cameraCoordinator,
            DPInput input, MapHandler mapHandler, IOutlineCoordinator outlineCoordinator,
            ISharedMaterials sharedMaterials, TabContext tabContext, ILoggerSource loggerSource,
            PreviewAtlasCatalog previewAtlasCatalog, IDataCatalog dataCatalog, IMapEditFacade mapEditFacade,
            RecentDyes recentDyes = null, PlacementPreview preview = null)
        {
            _view = view;
            _settings = settings;
            _cameraCoordinator = cameraCoordinator;
            _input = input;
            _mapHandler = mapHandler;
            _outlineCoordinator = outlineCoordinator;
            _sharedMaterials = sharedMaterials;
            _tabContext = tabContext;
            _logger = loggerSource.Create(Category);
            _previewAtlasCatalog = previewAtlasCatalog;
            _dataCatalog = dataCatalog;
            _mapEditFacade = mapEditFacade;
            _recentDyes = recentDyes;
            _preview = preview;
        }

        public void Initialize()
        {
            _finishPanel = new FinishPanel(_view.FinishPanel, _recentDyes);
            _finishPanel.Changed += OnFinishChanged;
            _mapHandler.MapInitialized += OnMapInitialized;

            _view.DecorationSelected += OnDecorationSelected;
            _view.SnapToGridChanged += OnSnapToGridChanged;
            _view.RotationSnappingChanged += OnRotationSnappingChanged;
            _view.RotationSensitivityChanged += OnRotationSensitivityChanged;
            InitializeAreaRemoval();

            foreach (DecorationData data in _dataCatalog.GetAllDecorations())
            {
                foreach (DecorationEntry entry in DecorationEntry.For(data))
                {
                    _previewAtlasCatalog.TryGetSprite(PreviewAtlasCategory.Objects, data.ShortName, out Sprite sprite);
                    _view.AddDecorationEntry(entry, sprite);
                }
            }

            _rotationSensitivity = _settings.DecorationRotationSensitivity.ToString(CultureInfo.InvariantCulture);
            _rotationSnapping = _settings.DecorationRotationSnapping;

            _view.SetRotationSensitivity(_rotationSensitivity);
            _view.SetSnapToGrid(_settings.DecorationSnapToGrid);
            _view.SetRotationSnapping(_rotationSnapping);
            _view.PushSelection();
        }

        public void Enable()
        {
            _tabContext.TileSelectionMode = TileSelectionMode.Nothing;
        }

        private void OnDecorationSelected(DecorationEntry entry, string query)
        {
            _selection.Select(entry, query);
            ShowSelection();
        }

        private void OnFinishChanged(PlacementFinish finish)
        {
            _selection.Change(finish);
            ShowSelection();
        }

        private void OnMapInitialized()
        {
            ResetPlacement();
            ClearTarget();
            _selection.Reset();
            if (_selection.Data != null) ShowSelection();
        }

        private void ShowSelection()
        {
            _selectedDecoration = _selection.Data;
            _finishPanel.Show(_selection.Name, _selection.Options, _selection.Settings);
            if (!_placingDecoration) _preview.Hide();
        }

        private void OnSnapToGridChanged(bool value)
        {
            _settings.DecorationSnapToGrid = value;
        }

        private void OnRotationSnappingChanged(bool value)
        {
            _rotationSnapping = value;
            _settings.DecorationRotationSnapping = value;
        }

        private void OnRotationSensitivityChanged(string value)
        {
            _rotationSensitivity = value;
            float.TryParse(value, NumberStyles.Any, CultureInfo.InvariantCulture, out float parsed);
            _settings.DecorationRotationSensitivity = parsed;
        }

        public void Tick()
        {
            if (_removingArea)
            {
                TickAreaRemoval();
                return;
            }

            float rotationEditSensitivity = 1;
            float.TryParse(_rotationSensitivity, NumberStyles.Any, CultureInfo.InvariantCulture, out rotationEditSensitivity);

            RaycastHit raycast = _cameraCoordinator.Current.CurrentRaycast;
            if (!raycast.transform)
            {
                _preview?.Hide();
                if (_placingDecoration && !_input.UpdatersShared.Placement.IsPressed())
                    ResetPlacement();
                if (!_placingDecoration) ClearTarget();
                return;
            }

            DecorationData data = _placingDecoration && _pressedData != null ? _pressedData : _selectedDecoration;
            PlacementFinish finish = _placingDecoration ? _pressedFinish : _selection.Finish;
            if (data == null)
            {
                return;
            }

            OverlayMesh overlayMesh = raycast.transform.GetComponent<OverlayMesh>();
            GroundMesh groundMesh = raycast.transform.GetComponent<GroundMesh>();
            LevelEntity levelEntity = raycast.transform.GetComponent<LevelEntity>();
            Dock dock = raycast.transform.GetComponent<Dock>();
            bool validDock = dock != null && dock.Tile != null && dock.Tile.GetDock(dock.Realm) == dock;
            bool caveHit = _cameraCoordinator.Current.HasCurrentCaveHit;

            if (data != _lastGhostData || finish != _lastGhostFinish || (!_ghostObject && data.Model.CanRetryPreview))
                RequestGhost(data, finish);

            bool floorHit = levelEntity is Floor && levelEntity.Valid;
            int targetFloor = _cameraCoordinator.Current.Level;
            if (floorHit)
            {
                targetFloor = levelEntity.Level;
            }
            else if (validDock)
            {
                targetFloor = dock.AnchorLevel;
            }
            if (_placingDecoration && _pressedData != null) targetFloor = _pressedFloor;

            Map map = _mapHandler.Map;

            if (!_placingDecoration)
                _position = CalculateCorrectedPosition(raycast.point, data, _settings.DecorationSnapToGrid);

            Tile placementTile = map ? map[Mathf.FloorToInt(_position.x / 4f), Mathf.FloorToInt(_position.z / 4f)] : null;
            if (!_placingDecoration)
            {
                // Deletion and outlines follow the hit even when placement snaps across a tile edge.
                if (caveHit && map)
                {
                    var hit = _cameraCoordinator.Current.CurrentCaveHit;
                    _targetedTile = map.Caves.IsOpen(hit.CellX, hit.CellY) ? map[hit.CellX, hit.CellY] : null;
                }
                else if (overlayMesh || groundMesh) _targetedTile = placementTile;
                else if (levelEntity && levelEntity.Valid) _targetedTile = levelEntity.Tile;
                else _targetedTile = validDock ? dock.Tile : null;
            }

            RefreshOutlines(targetFloor);

            bool showPreview = placementTile != null && _targetedTile != null &&
                (_placingDecoration || overlayMesh || groundMesh || caveHit || floorHit || validDock);
            if (_ghostObject && showPreview)
            {
                DockRealm realm = targetFloor < 0 ? DockRealm.Cave : DockRealm.Surface;
                Dock targetDock = map.GetDock(placementTile, realm);
                _position.y = targetDock != null
                    ? targetDock.Height * 0.1f
                    : map.GetInterpolatedHeightForLevel(_position.x, _position.z, targetFloor);
                if (data.Floating) _position.y = Mathf.Max(_position.y, 0);
                if (placementTile.GetTileContent(targetFloor)) _position.y += 0.25f;
                _preview?.Show(_ghostObject);
                _ghostObject.transform.position = _position;
            }
            else
            {
                _preview?.Hide();
            }

            if (_input.UpdatersShared.Deletion.WasPerformedThisFrame())
            {
                ResetPlacement();
                if (_targetedTile != null)
                {
                    foreach (Decoration decoration in _onTarget)
                    {
                        if (decoration.Valid) Remove(decoration);
                    }
                    _mapEditFacade.FinishAction();
                    ClearTarget();
                }
                return;
            }

            if (_input.DecorationUpdater.DeleteSingleObject.WasPressedThisFrame() &&
                !_placingDecoration && _view?.IsEditingText != true &&
                _targetedTile?.FindNearbyDecoration(targetFloor, _position) is Decoration occupied)
            {
                Remove(occupied);
                _mapEditFacade.FinishAction();
                ClearTarget();
                return;
            }

            if (!_ghostObject) return;
            bool allowed = showPreview &&
                (data.CornerOnly || placementTile.X < map.Width && placementTile.Y < map.Height) &&
                (targetFloor >= 0 || map.Caves.IsOpen(placementTile.X, placementTile.Y)) &&
                !placementTile.FindNearbyDecoration(targetFloor, _position);
            SetPreviewAllowed(allowed);

            if (_input.UpdatersShared.Placement.WasPressedThisFrame() && allowed)
            {
                _placingDecoration = true;
                _pressedData = data;
                _pressedFinish = finish;
                _pressedFloor = targetFloor;
                _dragStartPos = _cameraCoordinator.Current.MousePosition;
            }

            if (data.FixedRotation.HasValue)
            {
                _isScrollRotate = false;
                _rotation = data.FixedRotation.Value * Mathf.Rad2Deg;
                _ghostObject.transform.localRotation = Quaternion.Euler(0, _rotation, 0);
            }
            else if (_input.DecorationUpdater.SmoothObjectRotate.IsPressed())
            {
                _isScrollRotate = true;
                _rotation += _input.DecorationUpdater.SmoothObjectRotate.ReadValue<float>();
                _ghostObject.transform.localRotation = Quaternion.Euler(0, _rotation, 0);
            }
            else if (_input.DecorationUpdater.SnappyObjectRotate.IsPressed())
            {
                _isScrollRotate = true;
                if (_input.DecorationUpdater.SnappyObjectRotate.ReadValue<float>() > 0)
                {
                    _rotation += 11.25f;
                }
                else
                {
                    _rotation -= 11.25f;
                }
                _rotation = Mathf.Round(_rotation / 11.25f) * 11.25f;
                _ghostObject.transform.localRotation = Quaternion.Euler(0, _rotation, 0);
            }

            if (!data.FixedRotation.HasValue && !_isScrollRotate &&
                _input.UpdatersShared.Placement.ReadValue<float>() > 0 && _placingDecoration)
            {
                Vector2 dragEndPos = _cameraCoordinator.Current.MousePosition;
                Vector2 difference = dragEndPos - _dragStartPos;
                _rotation = -difference.x * rotationEditSensitivity;
                if (_rotationSnapping)
                {
                    _rotation = Mathf.Round(_rotation / 45f) * 45f;
                }
                _ghostObject.transform.localRotation = Quaternion.Euler(0, _rotation, 0);
            }

            if (_input.UpdatersShared.Placement.WasReleasedThisFrame() && _placingDecoration)
            {
                CompletePlacement(allowed ? placementTile : null, data, targetFloor);
            }
        }

        private void Remove(Decoration decoration)
        {
            _mapEditFacade.SetDecoration(decoration.Tile.X, decoration.Tile.Y, null, decoration.Position,
                decoration.Rotation, decoration.Level);
        }

        private void RequestGhost(DecorationData data, PlacementFinish finish)
        {
            _preview?.Hide();
            if (_ghostObject) Object.Destroy(_ghostObject);
            _ghostObject = null;
            _ghostLight = null;
            _lastGhostData = data;
            _lastGhostFinish = finish;
            int request = ++_previewRequest;
            if (!data.Model.CanRetryPreview) return;
            data.Model.CreateOrGetModel(_sharedMaterials.GhostMaterial, ghost =>
            {
                if (request != _previewRequest)
                {
                    Object.Destroy(ghost);
                    return;
                }
                ghost.SetActive(false);
                if (_isScrollRotate) ghost.transform.localRotation = Quaternion.Euler(0, _rotation, 0);
                _ghostLight = data.Finish.Apply(ghost, finish);
                _ghostObject = ghost;
                _previewAllowed = null;
            });
        }

        private void CompletePlacement(Tile placementTile, DecorationData data, int targetFloor)
        {
            if (placementTile != null)
            {
                float decorationPositionX = _position.x - placementTile.X * 4f;
                float decorationPositionY = _position.z - placementTile.Y * 4f;
                Vector2 decorationPosition = new Vector2(decorationPositionX, decorationPositionY);
                Decoration placed = _mapEditFacade.SetDecoration(placementTile.X, placementTile.Y, data,
                    decorationPosition, _rotation * Mathf.Deg2Rad, targetFloor, data.Floating, _pressedFinish);
                if (placed == null)
                {
                    _logger.Warning("Attempted placing decoration at X: " + decorationPosition.x + ", Y: " + decorationPosition.y);
                }
                else SetPreviewAllowed(false);
                _mapEditFacade.FinishAction();
            }

            ResetPlacement();
        }

        private void ResetPlacement()
        {
            _placingDecoration = false;
            _pressedData = null;
            if (_ghostObject) _ghostObject.transform.localRotation = Quaternion.identity;
            _isScrollRotate = false;
            _rotation = 0f;
        }

        private Vector3 CalculateCorrectedPosition(Vector3 originalPosition, DecorationData data, bool snapToGrid)
        {
            Vector3 pos = originalPosition;
            if (data.CenterOnly)
            {
                pos.x = Mathf.Floor(originalPosition.x / 4f) * 4f + 2f;
                pos.z = Mathf.Floor(originalPosition.z / 4f) * 4f + 2f;
            }
            else if (data.CornerOnly)
            {
                pos.x = Mathf.Floor((originalPosition.x + 2f) / 4f) * 4f;
                pos.z = Mathf.Floor((originalPosition.z + 2f) / 4f) * 4f;
            }
            else if (snapToGrid)
            {
                float distToCornerX = 2f - Mathf.Abs(originalPosition.x % 4f - 2f);
                float distToCornerZ = 2f - Mathf.Abs(originalPosition.z % 4f - 2f);
                Vector2 distVector = new Vector2(distToCornerX, distToCornerZ);
                float magnitude = distVector.magnitude;
                if (magnitude < CornerSnapDistance)
                {
                    pos.x = Mathf.Round(originalPosition.x / 4f) * 4f;
                    pos.z = Mathf.Round(originalPosition.z / 4f) * 4f;
                }
                else
                {
                    pos.x = Mathf.Floor(originalPosition.x / (4f / 3f)) * (4f / 3f) + (2f / 3f);
                    pos.z = Mathf.Floor(originalPosition.z / (4f / 3f)) * (4f / 3f) + (2f / 3f);
                }
            }

            return pos;
        }

        private void SetPreviewAllowed(bool allowed)
        {
            if (_previewAllowed == allowed) return;
            _previewAllowed = allowed;
            if (_ghostLight) _ghostLight.enabled = allowed;
            _previewBlock ??= new MaterialPropertyBlock();
            foreach (Renderer render in _ghostObject.GetComponentsInChildren<Renderer>(true))
            {
                render.GetPropertyBlock(_previewBlock);
                _previewBlock.SetColor(ShaderPropertyIds.BaseColor, allowed ? AllowedGhostColor : DisabledGhostColor);
                render.SetPropertyBlock(_previewBlock);
            }
        }

        public void Disable()
        {
            _finishPanel?.Close();
            _preview?.Hide();
            if (_removingArea) SetAreaRemovalMode(false);
            if (_ghostObject)
            {
                _ghostObject.SetActive(false);
            }
            ResetState();
        }

        public void Dispose()
        {
            _previewRequest++;
            _mapHandler.MapInitialized -= OnMapInitialized;
            _finishPanel?.Dispose();
            if (_ghostObject) Object.Destroy(_ghostObject);
        }

        private void RefreshOutlines(int level)
        {
            _onTarget.Clear();
            _targetedTile?.CollectDecorations(level, _onTarget);
            foreach (Decoration decoration in _outlined)
                if (!_onTarget.Contains(decoration)) _outlineCoordinator.RemoveObject(decoration, 1);
            _outlined.Clear();
            foreach (Decoration decoration in _onTarget)
            {
                _outlineCoordinator.AddObject(decoration, OutlineType.Neutral, 1);
                _outlined.Add(decoration);
            }
        }

        private void ClearTarget()
        {
            _targetedTile = null;
            foreach (Decoration decoration in _outlined)
                _outlineCoordinator.RemoveObject(decoration, 1);
            _outlined.Clear();
            _onTarget.Clear();
        }

        private void ResetState()
        {
            ResetPlacement();
            ClearTarget();
            _dragStartPos = new Vector2();

            _mapEditFacade.CancelAction();
        }
    }
}

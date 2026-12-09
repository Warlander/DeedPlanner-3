using System.Collections.Generic;
using UnityEngine;
using Warlander.Deedplanner.Cameras;
using Warlander.Deedplanner.Domain;
using Warlander.Deedplanner.Domain.Entities.Decorations;

namespace Warlander.Deedplanner.Editing
{
    public partial class DecorationUpdater
    {
        private const string SelectAreaHint = "Drag to select an area.";

        private readonly List<Vector2> _removalSegments = new List<Vector2>();
        private readonly List<Decoration> _areaMatches = new List<Decoration>();
        private readonly int[] _areaCategoryCounts = new int[(int)DecorationRemovalFilter.Other + 1];
        private bool _removingArea;
        private bool _drawingRemovalArea;
        private Map _removalMap;
        private MultiCamera _removalCamera;
        private int _removalLevel;
        private int _removalVisibility;
        private Vector2 _removalViewportSize;
        private bool _matchesInView;
        private string _removalMatchStatus;
        private string _shownRemovalScope;
        private Vector2Int _removalStart;
        private Vector2Int _removalEnd;
        private DecorationRemovalFilter _removalFilter;

        private void InitializeAreaRemoval()
        {
            _view.AreaRemovalModeChanged += SetAreaRemovalMode;
            _view.AreaRemovalFilterChanged += SetAreaRemovalFilter;
            _view.AreaRemovalRequested += RemovePreviewedObjects;
            _view.AreaSelectionCleared += ClearRemovalArea;
            _cameraCoordinator.CurrentCameraChanged += OnRemovalScopeChanged;
            _cameraCoordinator.LevelChanged += OnRemovalScopeChanged;
            _cameraCoordinator.ModeChanged += OnRemovalScopeChanged;
            _mapHandler.MapInitialized += OnRemovalScopeChanged;
        }

        private void SetAreaRemovalMode(bool enabled)
        {
            if (_removingArea == enabled) return;
            _removingArea = enabled;
            _tabContext.ShowMapHoverTooltip = !enabled;
            _view.SetAreaRemovalMode(enabled);
            if (!enabled)
            {
                ClearRemovalArea();
                return;
            }

            ResetState();
            if (_ghostObject) _ghostObject.SetActive(false);
            if (_targetedTile != null)
            {
                foreach (Decoration decoration in _targetedTile.GetDecorations())
                {
                    _outlineCoordinator.RemoveObject(decoration, 1);
                }
                _targetedTile = null;
            }
            _removalFilter = DecorationRemovalFilter.Vegetation;
            _view.SetAreaRemovalFilters(_removalFilter);
            _view.SetAreaRemovalCounts(null, null, null);
            ShowRemovalStatus(SelectAreaHint);
        }

        private void SetAreaRemovalFilter(DecorationRemovalFilter filter)
        {
            _removalFilter = filter;
            if (_removingArea && _removalMap) UpdateAreaMatches();
        }

        private void TickAreaRemoval()
        {
            MultiCamera camera = _cameraCoordinator.Current;
            Map map = _mapHandler.Map;
            string scope = RemovalScopeLabel(camera);
            if (scope != _shownRemovalScope || (_removalMap && !HasCurrentRemovalScope()))
            {
                OnRemovalScopeChanged();
            }
            if (_input.UI.Cancel.WasPressedThisFrame() ||
                (camera.MouseOver && _input.UpdatersShared.Deletion.WasPressedThisFrame()))
            {
                ClearRemovalArea();
                return;
            }
            if (!map || !camera.Screen || !camera.AttachedCamera) return;

            bool canPoint = camera.MouseOver && Cursor.visible;
            bool starting = canPoint && _input.UpdatersShared.Placement.WasPressedThisFrame();
            Vector2Int hovered = default;
            bool hasTile = (starting || (_drawingRemovalArea && canPoint)) &&
                LevelTileRaycast.TryGetTile(map, camera.CreateMouseRay(), camera.Level, out hovered);
            if (starting && hasTile)
            {
                ClearRemovalArea();
                _removalMap = map;
                _removalCamera = camera;
                _removalLevel = camera.Level;
                _removalVisibility = GetVisibility(map);
                _removalViewportSize = ((RectTransform)camera.Screen.transform).rect.size;
                _removalStart = _removalEnd = hovered;
                _drawingRemovalArea = true;
                map.CommandManager.Mutated += OnRemovalScopeChanged;
                ShowRemovalStatus("Release to select.");
            }
            if (!_removalMap) return;

            if (_drawingRemovalArea)
            {
                if (hasTile) _removalEnd = hovered;
                if (_input.UpdatersShared.Placement.WasReleasedThisFrame())
                {
                    if (!hasTile)
                    {
                        ClearRemovalArea();
                        return;
                    }
                    _drawingRemovalArea = false;
                    UpdateAreaMatches();
                }
                else if (!_input.UpdatersShared.Placement.IsPressed())
                {
                    ClearRemovalArea();
                    return;
                }
            }
            else if (_removalVisibility != GetVisibility(map))
            {
                UpdateAreaMatches();
            }

            Vector2Int min = Vector2Int.Min(_removalStart, _removalEnd);
            Vector2Int max = Vector2Int.Max(_removalStart, _removalEnd) + Vector2Int.one;
            RectTransform screen = (RectTransform)camera.Screen.transform;
            TileAreaProjection.WriteSegments(map, camera.AttachedCamera, screen.rect, _removalLevel, min, max, _removalSegments);
            UpdateRemovalVisibility(camera.AttachedCamera);
            _view.ShowRemovalArea(screen, _removalSegments, max - min, scope);
        }

        private void UpdateAreaMatches()
        {
            _areaMatches.Clear();
            _removalVisibility = GetVisibility(_removalMap);
            if (_drawingRemovalArea) return;

            System.Array.Clear(_areaCategoryCounts, 0, _areaCategoryCounts.Length);
            CollectAreaMatches(_removalMap, _removalStart, _removalEnd, _removalLevel, _removalFilter, _areaMatches, _areaCategoryCounts);
            int trees = _areaCategoryCounts[(int)DecorationRemovalFilter.Trees];
            int bushes = _areaCategoryCounts[(int)DecorationRemovalFilter.Bushes];
            int other = _areaCategoryCounts[(int)DecorationRemovalFilter.Other];
            _view.SetAreaRemovalCounts(trees, bushes, other);
            _removalMatchStatus = _removalFilter == DecorationRemovalFilter.None
                ? "Select an object category."
                : _areaMatches.Count == 0 ? "No visible matches."
                : $"{_areaMatches.Count:N0} selected";
            UpdateRemovalVisibility(_removalCamera.AttachedCamera);
            ShowRemovalStatus(_removalMatchStatus);
        }

        private void UpdateRemovalVisibility(Camera camera)
        {
            bool matchesInView = true;
            foreach (Decoration decoration in _areaMatches)
            {
                Vector3 point = camera.WorldToViewportPoint(decoration.transform.position);
                if (point.z >= camera.nearClipPlane && point.x >= 0f && point.x <= 1f && point.y >= 0f && point.y <= 1f) continue;
                matchesInView = false;
                break;
            }
            if (matchesInView == _matchesInView) return;
            _matchesInView = matchesInView;
            if (_areaMatches.Count > 0) ShowRemovalStatus(_removalMatchStatus);
        }

        internal static void CollectAreaMatches(Map map, Vector2Int start, Vector2Int end, int level,
            DecorationRemovalFilter filter, List<Decoration> matches, int[] counts = null)
        {
            if (!map.RenderDecorations) return;
            Vector2Int min = Vector2Int.Min(start, end);
            Vector2Int max = Vector2Int.Max(start, end);
            if (max.x == map.Width - 1) max.x++;
            if (max.y == map.Height - 1) max.y++;
            for (int x = min.x; x <= max.x; x++)
            {
                for (int y = min.y; y <= max.y; y++)
                {
                    foreach (Decoration decoration in map[x, y].GetDecorations())
                    {
                        if (decoration.Level != level || !decoration.gameObject.activeSelf ||
                            (decoration.Data.Floating && !map.RenderShips)) continue;
                        if (decoration.Data.Tree && !map.RenderTrees || decoration.Data.Bush && !map.RenderBushes) continue;

                        DecorationRemovalFilter category = decoration.Data.Tree ? DecorationRemovalFilter.Trees
                            : decoration.Data.Bush ? DecorationRemovalFilter.Bushes : DecorationRemovalFilter.Other;
                        if (counts != null) counts[(int)category]++;
                        if ((filter & category) != 0) matches.Add(decoration);
                    }
                }
            }
        }

        private void RemovePreviewedObjects()
        {
            if (!_removingArea || _drawingRemovalArea || _areaMatches.Count == 0) return;
            if (!HasCurrentRemovalScope())
            {
                OnRemovalScopeChanged();
                return;
            }
            if (_removalVisibility != GetVisibility(_removalMap))
            {
                UpdateAreaMatches();
                return;
            }
            UpdateRemovalVisibility(_removalCamera.AttachedCamera);
            if (!_matchesInView) return;
            Decoration[] matches = _areaMatches.ToArray();
            ClearRemovalArea();
            _mapEditFacade.RemoveSelectedDecorations(matches);
            ShowRemovalStatus(matches.Length == 1
                ? "Removed 1 object. Undo to restore."
                : $"Removed {matches.Length:N0} objects. Undo to restore.");
        }

        private bool HasCurrentRemovalScope()
        {
            return _removalMap && _removalMap == _mapHandler.Map &&
                _removalCamera == _cameraCoordinator.Current && _removalCamera.Level == _removalLevel &&
                _removalCamera.isActiveAndEnabled && _removalCamera.Screen &&
                ((RectTransform)_removalCamera.Screen.transform).rect.size == _removalViewportSize;
        }

        private void OnRemovalScopeChanged()
        {
            if (_removingArea) ClearRemovalArea();
        }

        private void ClearRemovalArea()
        {
            if (_removalMap)
            {
                _removalMap.CommandManager.Mutated -= OnRemovalScopeChanged;
            }
            _removalMap = null;
            _removalCamera = null;
            _drawingRemovalArea = false;
            _areaMatches.Clear();
            _view.HideRemovalArea();
            _view.SetAreaRemovalCounts(null, null, null);
            if (_removingArea) ShowRemovalStatus(SelectAreaHint);
        }

        private void ShowRemovalStatus(string status)
        {
            _shownRemovalScope = RemovalScopeLabel(_cameraCoordinator.Current);
            bool hasMatches = _areaMatches.Count > 0;
            if (hasMatches && !_matchesInView) status = "Bring all matches into view.";
            _view.ShowAreaRemovalStatus(_shownRemovalScope, status, hasMatches && _matchesInView, _removalMap);
        }

        private string RemovalScopeLabel(MultiCamera camera)
        {
            string level = camera.Level < 0 ? $"Cave {camera.Level}" : $"Floor {camera.Level + 1}";
            return _cameraCoordinator.IsOnlyRenderingCamera(camera) ? level : $"View {camera.ScreenId + 1} · {level}";
        }

        private static int GetVisibility(Map map)
        {
            return map.RenderDecorations ? 1 | (map.RenderTrees ? 2 : 0) |
                (map.RenderBushes ? 4 : 0) | (map.RenderShips ? 8 : 0) : 0;
        }
    }
}

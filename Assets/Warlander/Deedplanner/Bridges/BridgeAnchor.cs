using UnityEngine;
using Warlander.Deedplanner.Caves;
using Warlander.Deedplanner.Docks;
using Warlander.Deedplanner.Domain;

namespace Warlander.Deedplanner.Bridges
{
    internal readonly struct BridgeAnchor
    {
        private readonly int _level;
        private readonly Vector2Int _across;

        public Vector2Int TilePosition { get; }
        public Vector2Int Corner { get; }

        public BridgeAnchor(Vector2Int spanTile, bool vertical, bool start, int level)
        {
            _level = level;
            Vector2Int along = vertical ? Vector2Int.up : Vector2Int.right;
            Vector2Int across = vertical ? Vector2Int.right : Vector2Int.up;
            TilePosition = start ? spanTile - along : spanTile + along;
            // Saved spans use opposite corners at the two ends.
            Corner = start ? spanTile : spanTile + Vector2Int.one;
            _across = start ? across : -across;
        }

        private bool OnGround => _level == 0 || _level == -1;
        private DockRealm Realm => _level < 0 ? DockRealm.Cave : DockRealm.Surface;

        public float GetHeight(Map map) => map[TilePosition]?.GetFloorTopHeight(_level) ?? CornerHeight(map[Corner]);

        public bool IsEven(Map map, int width)
        {
            float height = GetHeight(map);
            bool checkBorder = OnGround;
            bool even = true;
            for (int lane = 0; lane < width; lane++)
            {
                Vector2Int offset = _across * lane;
                Tile tile = map[TilePosition + offset];
                Vector2Int corner = Corner + offset;
                float? landing = tile.GetFloorTopHeight(_level);
                checkBorder |= tile.GetDock(Realm) != null;
                even &= landing.HasValue ? landing.Value == height
                    : CornerHeight(map[corner]) == height && CornerHeight(map[corner + _across]) == height;
            }

            return !checkBorder || even;
        }

        private float CornerHeight(Tile corner)
        {
            int height = _level < 0 ? CaveLevel.GetAbsoluteHeight(corner.CaveHeight, _level)
                : corner.SurfaceHeight + _level * 30;
            return OnGround ? height : height + Tile.FloorThickness;
        }
    }
}

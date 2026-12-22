using UnityEngine;
using Warlander.Deedplanner.Caves;
using Warlander.Deedplanner.Docks;

namespace Warlander.Deedplanner.Domain.Entities.Walls
{
    public readonly struct WallSpan
    {
        public int AbsoluteHeight { get; }
        public int Slope { get; }
        public Vector3 Position { get; }
        public bool Bottom { get; }

        // Reversing swaps the mesh's starting corner, but leaves the map edge unchanged.
        internal static int ModelSlope(int slope, bool reversed) => reversed ? -slope : slope;

        internal static Vector3 ModelOffset(int slope, bool reversed) =>
            reversed ? Vector3.zero : new Vector3(-4f, -0.1f * slope, 0);

        public WallSpan(Tile tile, int level, bool horizontal, WallSupportSide side, WallData data)
            : this(tile, level, horizontal, side)
        {
            if (Bottom || data.HouseWall)
                return;

            int below = level < 0 ? level + 1 : level - 1;
            Wall support = horizontal ? tile.GetHorizontalWallOrFence(below) : tile.GetVerticalWallOrFence(below);
            if (!support)
                return;

            // The upper fence model leaves a gap for a floor. A wall directly underneath closes it.
            var lower = new WallSpan(tile, below, horizontal, support.SupportSide);
            Bottom = AbsoluteHeight - lower.AbsoluteHeight == CaveLevel.HeightUnitsPerStorey && Slope == lower.Slope;
        }

        public WallSpan(Tile tile, int level, bool horizontal, WallSupportSide side)
        {
            Tile support = side == WallSupportSide.Tile ? tile : side == WallSupportSide.OppositeTile
                ? tile.Map.GetRelativeTile(tile, horizontal ? 0 : -1, horizontal ? -1 : 0) : null;
            Dock dock = support?.GetDock(level < 0 ? DockRealm.Cave : DockRealm.Surface);
            int height = level < 0 ? tile.CaveHeight : tile.SurfaceHeight;
            if (dock != null)
            {
                int offset = level < 0 ? CaveLevel.GetHeightOffset(dock.AnchorLevel) : dock.AnchorLevel * 30;
                height = dock.Height - offset;
            }
            AbsoluteHeight = level < 0 ? CaveLevel.GetAbsoluteHeight(height, level) : height + level * 30;
            Position = new Vector3(tile.X * 4, AbsoluteHeight * 0.1f, tile.Y * 4);
            Bottom = level == 0 || level == -1;
            Tile end = tile.Map.GetRelativeTile(tile, horizontal ? 1 : 0, horizontal ? 0 : 1);
            Slope = dock != null || end == null ? 0 : height - (level < 0 ? end.CaveHeight : end.SurfaceHeight);
        }
    }
}

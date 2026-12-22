using UnityEngine;
using Warlander.Deedplanner.Domain;

namespace Warlander.Deedplanner.Bridges
{
    public static class BridgeSpanValidator
    {
        public static bool Validate(Map map, TileCoords start, TileCoords end, out string error)
        {
            var span = start == null || end == null ? null : new BridgeSpan(start, end);
            return Validate(map, span, out error);
        }

        public static bool Validate(Map map, BridgeSpan span, out string error)
        {
            error = string.Empty;
            if (span == null)
            {
                error = "Select start and end tiles.";
                return false;
            }
            TileCoords start = span.Start;
            TileCoords end = span.End;
            if (map == null)
            {
                error = "No map loaded.";
                return false;
            }
            if ((start.Level >= 0) != (end.Level >= 0))
            {
                error = "Bridge cannot go from surface to cave.";
                return false;
            }

            int bridgeLength = span.Length;
            if (bridgeLength < 1)
            {
                error = "Bridge must span at least one tile.";
                return false;
            }
            if (bridgeLength > BridgeDefaults.MaxLength)
            {
                error = $"Bridge cannot be longer than {BridgeDefaults.MaxLength} tiles.";
                return false;
            }
            if (Mathf.Min(start.X, end.X) < 0 || Mathf.Max(start.X, end.X) >= map.Width - 1
                || Mathf.Min(start.Y, end.Y) < 0 || Mathf.Max(start.Y, end.Y) >= map.Height - 1)
            {
                error = "Too close to the map edge - each end of a bridge needs an anchor tile.";
                return false;
            }

            var startAnchor = new BridgeAnchor(span.MinTile, span.Vertical, true, start.Level);
            var endAnchor = new BridgeAnchor(span.MaxTile, span.Vertical, false, end.Level);
            if (!startAnchor.IsEven(map, span.Width) || !endAnchor.IsEven(map, span.Width))
            {
                error = "Bridge cannot start or end on uneven ground - all tiles at each end must have equal height.";
                return false;
            }

            for (int x = span.MinTile.x; x <= span.MaxTile.x; x++)
            {
                for (int y = span.MinTile.y; y <= span.MaxTile.y; y++)
                {
                    if (map[x, y].GetBridgePart(start.Level < 0) != null)
                    {
                        error = "Bridge would intersect an existing bridge.";
                        return false;
                    }
                }
            }
            return true;
        }
    }
}

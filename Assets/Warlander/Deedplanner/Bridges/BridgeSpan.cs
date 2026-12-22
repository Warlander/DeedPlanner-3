using UnityEngine;
using Warlander.Deedplanner.Domain;

namespace Warlander.Deedplanner.Bridges
{
    public sealed class BridgeSpan
    {
        public TileCoords First { get; }
        public TileCoords Second { get; }
        public bool Vertical { get; }
        public bool Reversed => Vertical ? First.Y > Second.Y : First.X > Second.X;
        public TileCoords Start => Reversed ? Second : First;
        public TileCoords End => Reversed ? First : Second;
        public Vector2Int MinTile { get; }
        public Vector2Int MaxTile { get; }
        public int Length { get; }
        public int Width { get; }
        public bool CanTurn { get; }

        public BridgeSpan(TileCoords first, TileCoords second, bool verticalWhenSquare = false)
        {
            First = first;
            Second = second;
            int dx = Mathf.Abs(second.X - first.X);
            int dy = Mathf.Abs(second.Y - first.Y);
            CanTurn = dx == dy && dx >= 2 && dx % 2 == 0;
            Vertical = dy > dx || (CanTurn && verticalWhenSquare);
            Length = Mathf.Max(dx, dy) - 1;
            Width = Mathf.Min(dx, dy) + 1;

            // Both selected tiles are landings, outside the bridge itself.
            Vector2Int along = Vertical ? Vector2Int.up : Vector2Int.right;
            MinTile = new Vector2Int(Mathf.Min(first.X, second.X), Mathf.Min(first.Y, second.Y)) + along;
            MaxTile = new Vector2Int(Mathf.Max(first.X, second.X), Mathf.Max(first.Y, second.Y)) - along;
        }

        public bool IsTurnTile(int x, int y) => CanTurn
            && x == (First.X + Second.X) / 2 && y == (First.Y + Second.Y) / 2;
    }
}

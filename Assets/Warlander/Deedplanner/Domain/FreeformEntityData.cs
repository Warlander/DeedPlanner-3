using System.Globalization;
using System.Xml;
using UnityEngine;

namespace Warlander.Deedplanner.Domain
{
    public class FreeformEntityData : EntityData
    {
        public float X { get; }
        public float Y { get; }
        public bool FloatOnWater { get; }

        public FreeformEntityData(int floor, EntityType type, float x, float y, bool floatOnWater) : base(floor, type)
        {
            X = x;
            Y = y;
            FloatOnWater = floatOnWater;
        }

        public override void Apply(Tile tile, Transform targetTransform)
        {
            float x = tile.X * 4 + X;
            float z = tile.Y * 4 + Y;
            float height = GetPlacementHeight(tile, x, z, Level, FloatOnWater);
            targetTransform.localPosition = new Vector3(x, height, z);
        }

        internal static float GetPlacementHeight(Tile tile, float x, float z, int level, bool floatOnWater)
        {
            float? top = tile.GetFloorTopHeight(level);
            if (top.HasValue)
            {
                float height = top.Value * 0.1f;
                return floatOnWater ? Mathf.Max(height, 0) : height;
            }

            float terrain = tile.Map.GetInterpolatedHeightForLevel(x, z, level);
            if (floatOnWater) terrain = Mathf.Max(terrain, 0);
            return tile.GetTileContent(level) ? terrain + Tile.FloorThickness * 0.1f : terrain;
        }

        public override void Serialize(XmlDocument document, XmlElement localRoot)
        {
            localRoot.SetAttribute("x", X.ToString(CultureInfo.InvariantCulture));
            localRoot.SetAttribute("y", Y.ToString(CultureInfo.InvariantCulture));
        }
        
        public override bool Equals(object other)
        {
            if (!(other is FreeformEntityData data))
            {
                return false;
            }

            return Level == data.Level && Type == data.Type && X == data.X && Y == data.Y;
        }

        public override int GetHashCode()
        {
            return (int)Type * 100 + Level + (int)(X * 1000000) + (int)(Y * 100000000);
        }

        public override string ToString()
        {
            return "Entity floor " + Level + " type " + Type + " X " + X + " Y " + Y;
        }
    }
}

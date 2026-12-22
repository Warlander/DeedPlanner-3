using System.Reflection;
using System.Runtime.Serialization;
using NUnit.Framework;
using UnityEngine;
using Warlander.Deedplanner.Domain;

namespace Warlander.Deedplanner.Bridges.Tests
{
    public class BridgeGeometryTests
    {
        [TestCase(4, 7, 6, 9)]
        [TestCase(4, 9, 6, 7)]
        [TestCase(6, 7, 4, 9)]
        [TestCase(6, 9, 4, 7)]
        public void TurningSquareSpanKeepsThreeLanesAndOrdersLevelsAlongTheNewAxis(int x, int y, int endX, int endY)
        {
            var first = new TileCoords(x, y, 1);
            var second = new TileCoords(endX, endY, 2);
            var horizontal = new BridgeSpan(first, second);
            Assert.That(horizontal.IsTurnTile(5, 8), Is.True);
            Assert.That(horizontal.IsTurnTile(5, 7), Is.False);
            Assert.That(horizontal.IsTurnTile(x, y), Is.False);
            Assert.That(horizontal.Vertical, Is.False);
            Assert.That(horizontal.Start.Level, Is.EqualTo(x < endX ? 1 : 2));
            Assert.That(horizontal.MinTile, Is.EqualTo(new Vector2Int(5, 7)));
            Assert.That(horizontal.MaxTile, Is.EqualTo(new Vector2Int(5, 9)));

            var vertical = new BridgeSpan(first, second, true);
            Assert.That(vertical.Vertical, Is.True);
            Assert.That(vertical.IsTurnTile(5, 8), Is.True);
            Assert.That(vertical.Start.Level, Is.EqualTo(y < endY ? 1 : 2));
            Assert.That(vertical.End.Level, Is.EqualTo(y < endY ? 2 : 1));
            Assert.That(vertical.MinTile, Is.EqualTo(new Vector2Int(4, 8)));
            Assert.That(vertical.MaxTile, Is.EqualTo(new Vector2Int(6, 8)));
            Assert.That(vertical.Width, Is.EqualTo(3));
            Assert.That(vertical.Length, Is.EqualTo(1));
        }

        [TestCase(1, 2, true)]
        [TestCase(2, 1, false)]
        [TestCase(2, 4, true)]
        [TestCase(4, 2, false)]
        [TestCase(1, 1, false)]
        public void OnlySquareSelectionsWithACenterTileCanTurn(int x, int y, bool vertical)
        {
            var span = new BridgeSpan(new TileCoords(0, 0, 0), new TileCoords(x, y, 0), !vertical);
            Assert.That(span.CanTurn, Is.False);
            Assert.That(span.Vertical, Is.EqualTo(vertical));
        }

        [TestCase(true, 1, 1)]
        [TestCase(false, 1, 1)]
        [TestCase(true, 1, 2)]
        [TestCase(false, 1, 2)]
        [TestCase(true, 1, 3)]
        [TestCase(false, 1, 3)]
        [TestCase(true, 2, 3)]
        [TestCase(false, 2, 3)]
        [TestCase(true, 5, 1)]
        [TestCase(false, 5, 1)]
        [TestCase(true, 5, 3)]
        [TestCase(false, 5, 3)]
        public void PartSides_FollowLanesRegardlessOfLength(bool vertical, int length, int width)
        {
            var bridge = (Bridge)FormatterServices.GetUninitializedObject(typeof(Bridge));
            MethodInfo getPartSide = typeof(Bridge).GetMethod("GetPartSide",
                BindingFlags.Instance | BindingFlags.NonPublic);
            int startX = 4;
            int startY = 7;
            int endX = startX + (vertical ? width : length) - 1;
            int endY = startY + (vertical ? length : width) - 1;

            for (int segment = 0; segment < length; segment++)
            {
                for (int lane = 0; lane < width; lane++)
                {
                    int x = startX + (vertical ? lane : segment);
                    int y = startY + (vertical ? segment : lane);
                    BridgePartSide expected = width == 1 ? BridgePartSide.NARROW
                        : lane == 0 ? BridgePartSide.RIGHT
                        : lane == width - 1 ? BridgePartSide.LEFT : BridgePartSide.CENTER;

                    object actual = getPartSide.Invoke(bridge,
                        new object[] { startX, startY, endX, endY, x, y, vertical });

                    Assert.That(actual, Is.EqualTo(expected), $"Segment {segment}, lane {lane}");
                }
            }
        }

        [TestCase(true)]
        [TestCase(false)]
        public void Width_WhenWiderThanLong_CountsAllLanes(bool vertical)
        {
            var bridge = (Bridge)FormatterServices.GetUninitializedObject(typeof(Bridge));
            typeof(Bridge).GetProperty("Data").SetValue(bridge,
                new BridgeData("Test", 3, 0, null, null, null, false));
            SetField(bridge, "verticalOrientation", vertical);
            SetField(bridge, "firstX", 4);
            SetField(bridge, "firstY", 7);
            SetField(bridge, "secondX", vertical ? 6 : 4);
            SetField(bridge, "secondY", vertical ? 7 : 9);

            MethodInfo getWidth = typeof(Bridge).GetMethod("GetBridgeWidth",
                BindingFlags.Instance | BindingFlags.NonPublic);

            Assert.That(getWidth.Invoke(bridge, null), Is.EqualTo(3));
        }

        private static void SetField(Bridge bridge, string name, object value)
        {
            typeof(Bridge).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)
                .SetValue(bridge, value);
        }
    }
}

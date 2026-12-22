using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using Warlander.Deedplanner.Domain.Entities.Floors;
using Warlander.Deedplanner.Domain.Entities.Walls;
using Warlander.Deedplanner.Logging;
using Warlander.Deedplanner.Rendering.Assets;

namespace Warlander.Deedplanner.Editing.Tests
{
    public class WallUpdaterTests
    {
        private readonly List<Object> _objects = new List<Object>();

        [TearDown]
        public void TearDown()
        {
            foreach (Object instance in _objects)
            {
                Object.DestroyImmediate(instance);
            }
            _objects.Clear();
        }

        [Test]
        public void ShouldReverseAutomatically_MissingHorizontalNeighborUsesNoFloor()
        {
            Assert.That(ShouldReverseAutomatically(CreateFloor(), null, true), Is.True);
        }

        [Test]
        public void ShouldReverseAutomatically_MissingVerticalNeighborUsesNoFloor()
        {
            Assert.That(ShouldReverseAutomatically(null, null, false), Is.False);
        }

        [Test]
        public void GetFloor_MissingBoundaryTileReturnsNull()
        {
            MethodInfo method = typeof(WallUpdater).GetMethod(
                "GetFloor", BindingFlags.Static | BindingFlags.NonPublic);
            Assert.That(method, Is.Not.Null);

            var floor = (Floor)method.Invoke(null, new object[] { null, 0 });

            Assert.That(floor, Is.Null);
        }

        [TestCase(true, 7)]
        [TestCase(false, -7)]
        public void LoadingWallIsSelectableOnItsOwnEdgeFromBothSides(bool horizontal, int slope)
        {
            Wall wall = CreateWall(horizontal, false, slope);
            Physics.SyncTransforms();
            MeshCollider collider = wall.GetComponent<MeshCollider>();

            Assert.That(collider.sharedMesh.bounds.center.x, Is.EqualTo(-2f).Within(0.001f));
            AssertHeight(collider, horizontal, 0.1f, 0, slope, 3f);
            AssertHeight(collider, horizontal, 3.9f, 0, slope, 0f, true);
            Assert.That(collider.Raycast(VerticalRay(collider, horizontal, 6, 0), out _, 20), Is.False);
        }

        [TestCase(true, true, 7)]
        [TestCase(true, false, -7)]
        [TestCase(false, true, -7)]
        [TestCase(false, false, 7)]
        public void SelectionFollowsCanopyAndSlopedOverhang(bool horizontal, bool reversed, int slope)
        {
            var source = new GameObject("Wall", typeof(MeshFilter), typeof(MeshRenderer));
            var panel = new Mesh
            {
                vertices = new[] { new Vector3(-0.5f, 0, -0.125f), new Vector3(4.25f, 0, 0.125f), Vector3.up * 3 },
                triangles = new[] { 0, 1, 2 }
            };
            source.GetComponent<MeshFilter>().sharedMesh = panel;
            var canopy = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Object.DestroyImmediate(canopy.GetComponent<Collider>());
            canopy.transform.SetParent(source.transform, false);
            canopy.transform.localPosition = new Vector3(2f, 2f, -1.44f);
            canopy.transform.localRotation = Quaternion.Euler(0, 90, 0);
            canopy.transform.localScale = new Vector3(0.25f, 0.1f, 1f);
            Wall wall = CreateWall(horizontal, reversed, slope, source);
            _objects.Add(panel);
            MeshCollider collider = wall.GetComponent<MeshCollider>();
            Mesh selection = collider.sharedMesh;
            Assert.That(selection, Is.Not.Null, "Missing initial selection mesh");
            wall.gameObject.SetActive(false);
            collider.enabled = false;
            wall.UpdateModel(slope, true);
            Assert.That(wall.Model, Is.Not.Null, "The model must finish loading while the level is hidden");
            Assert.That(collider.enabled, Is.False);
            Assert.That(collider.sharedMesh, Is.SameAs(selection), "Hidden wall lost its selection mesh");
            wall.gameObject.SetActive(true);
            collider.enabled = true;
            Physics.SyncTransforms();

            Assert.That(collider.sharedMesh, Is.SameAs(selection), "Reactivated wall lost its selection mesh");
            Bounds bounds = selection.bounds;
            Assert.That(bounds.center.x, Is.EqualTo(reversed ? -1.875f : -2.125f).Within(0.001f));
            Assert.That(bounds.center.z, Is.EqualTo(reversed ? 0.72f : -0.72f).Within(0.001f));
            float depth = reversed ? 1.4f : -1.4f;
            AssertHeight(collider, horizontal, 2, depth, slope, 3.015f);
            AssertHeight(collider, horizontal, 4.2f, 0, slope, -0.015f, true);
            Assert.That(collider.Raycast(VerticalRay(collider, horizontal, 2, -depth), out _, 20), Is.False);
        }

        [Test]
        public void EmptyModelRetainsASelectableEdgeAtTheCurrentSlope()
        {
            Wall wall = CreateWall(false, true, 0, new GameObject("Empty"));
            wall.UpdateModel(-5, false);
            Physics.SyncTransforms();

            AssertHeight(wall.GetComponent<MeshCollider>(), false, 3, 0, -5, 3f);
        }

        private Wall CreateWall(bool horizontal, bool reversed, int slope, GameObject source = null)
        {
            var root = new GameObject("Wall selection");
            _objects.Add(root);
            root.transform.SetPositionAndRotation(new Vector3(20, horizontal ? -3 : 6, 12),
                Quaternion.Euler(0, horizontal ? 180 : 90, 0));
            var wall = root.AddComponent<Wall>();
            ModelHandle model = null;
            if (source)
            {
                _objects.Add(source);
                model = new WurmAssetFacade(new LoggerSource()).GetModel(source.name, 0);
                const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
                typeof(ModelHandle).GetField("_modelRoot", flags).SetValue(model, source);
                typeof(ModelHandle).GetField("_originalModel", flags).SetValue(model, source);
            }
            var data = new WallData(model, model, "Wall", "wall", System.Array.Empty<string[]>(), Color.white, 1,
                true, false, false, null, null);
            wall.Initialize(null, data, reversed, slope);
            return wall;
        }

        private static Ray VerticalRay(Collider collider, bool horizontal, float distance, float depth, bool below = false)
        {
            Vector3 point = collider.transform.position + (horizontal ? Vector3.right : Vector3.forward) * distance
                + (horizontal ? Vector3.back : Vector3.right) * depth;
            Vector3 direction = below ? Vector3.up : Vector3.down;
            return new Ray(point - direction * 10, direction);
        }

        private static void AssertHeight(Collider collider, bool horizontal, float distance, float depth, int slope,
            float height, bool below = false)
        {
            Ray ray = VerticalRay(collider, horizontal, distance, depth, below);
            Assert.That(collider.Raycast(ray, out RaycastHit hit, 20), Is.True);
            float expected = collider.transform.position.y + height - distance * slope * 0.025f;
            Assert.That(hit.point.y, Is.EqualTo(expected).Within(0.001f));
        }

        private Floor CreateFloor()
        {
            var gameObject = new GameObject("Floor");
            _objects.Add(gameObject);
            return gameObject.AddComponent<Floor>();
        }

        private static bool ShouldReverseAutomatically(Floor currentFloor, Floor nearFloor, bool horizontal)
        {
            MethodInfo method = typeof(WallUpdater).GetMethod(
                "ShouldReverseAutomatically", BindingFlags.Static | BindingFlags.NonPublic);
            Assert.That(method, Is.Not.Null);
            return (bool)method.Invoke(null, new object[] { currentFloor, nearFloor, horizontal });
        }
    }
}

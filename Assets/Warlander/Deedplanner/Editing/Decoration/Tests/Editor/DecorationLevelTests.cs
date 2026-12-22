using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Xml;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using Warlander.Deedplanner.Cameras;
using Warlander.Deedplanner.Caves;
using Warlander.Deedplanner.Docks;
using Warlander.Deedplanner.Domain;
using Warlander.Deedplanner.Domain.Entities.Caves;
using Warlander.Deedplanner.Domain.Entities.Decorations;
using Warlander.Deedplanner.Domain.Entities.Floors;
using Warlander.Deedplanner.Domain.Entities.Grounds;
using Warlander.Deedplanner.Inputs;
using Warlander.Deedplanner.Logging;
using Warlander.Deedplanner.Persistence;
using Warlander.Deedplanner.Rendering.Assets;
using Warlander.Deedplanner.Rendering.Outline;
using Warlander.Deedplanner.Settings;
using Warlogic.Settings;
using Object = UnityEngine.Object;
using UnityInputSettings = UnityEngine.InputSystem.InputSettings;

namespace Warlander.Deedplanner.Editing.Tests
{
    public class DecorationLevelTests
    {
        private static readonly PlacementFinish SampleFinish = new PlacementFinish("custom-material",
            new Color32(0, 144, 255, 255), new Color32(255, 0, 20, 255));

        private DecorationFixture _fixture;
        private UnityInputSettings _originalInputSettings;
        private UnityInputSettings _testInputSettings;

        [SetUp]
        public void SetUp()
        {
            _originalInputSettings = InputSystem.settings;
            _testInputSettings = Object.Instantiate(_originalInputSettings);
            _testInputSettings.SetInternalFeatureFlag("RUN_PLAYER_UPDATES_IN_EDIT_MODE", true);
            InputSystem.settings = _testInputSettings;
            _fixture = new DecorationFixture();
        }

        [TearDown]
        public void TearDown()
        {
            _fixture?.Dispose();
            InputSystem.settings = _originalInputSettings;
            Object.DestroyImmediate(_testInputSettings);
        }

        [TestCase(-1, 0)]
        [TestCase(0, -1)]
        [TestCase(1, 0)]
        [TestCase(-2, -1)]
        public void RightClick_DeletesOnlyTargetLevelAndPreservesOtherLevelsThroughHistory(int level, int otherLevel)
        {
            _fixture.TargetLevel(level);
            Decoration other = _fixture.AddDecoration(otherLevel, new Vector2(2, 2));
            Decoration first = _fixture.AddDecoration(level, new Vector2(1, 1));
            Decoration second = _fixture.AddDecoration(level, new Vector2(3, 3));
            _fixture.Map.CommandManager.FinishAction();

            _fixture.MouseButton(MouseButton.Right);

            Assert.That(_fixture.Tile.GetDecorations(), Is.EquivalentTo(new[] { other }));
            _fixture.Map.CommandManager.Undo();
            Assert.That(_fixture.Tile.GetDecorations(), Is.EquivalentTo(new[] { other, first, second }));
            _fixture.Map.CommandManager.Redo();
            Assert.That(_fixture.Tile.GetDecorations(), Is.EquivalentTo(new[] { other }));
        }

        [Test]
        public void RightClick_RealGroundHitDeletesSurfaceTreeAndPreservesCaveObject()
        {
            _fixture.TargetGround();
            Decoration surface = _fixture.AddDecoration(0, new Vector2(2, 2));
            Decoration cave = _fixture.AddDecoration(-1, new Vector2(2, 2));
            _fixture.Map.CommandManager.FinishAction();

            _fixture.MouseButton(MouseButton.Right);

            Assert.That(_fixture.Tile.GetDecorations(), Is.EquivalentTo(new[] { cave }));
            _fixture.Map.CommandManager.Undo();
            Assert.That(_fixture.Tile.GetDecorations(), Is.EquivalentTo(new[] { surface, cave }));
        }

        [Test]
        public void LeftClick_RealGroundHitPlacesSurfaceObject()
        {
            _fixture.TargetGround();

            _fixture.MouseButton(MouseButton.Left);
            _fixture.ReleaseMouse();

            Assert.That(_fixture.Tile.GetDecorations().Single().Level, Is.Zero);
        }

        [TestCase(-1, 0)]
        [TestCase(0, -1)]
        [TestCase(1, 0)]
        [TestCase(-2, -1)]
        public void DeleteKey_SkipsCloserObjectOnAnotherLevel(int level, int otherLevel)
        {
            _fixture.TargetLevel(level);
            Decoration other = _fixture.AddDecoration(otherLevel, new Vector2(2, 2));
            _fixture.AddDecoration(level, new Vector2(2.1f, 2));
            _fixture.Map.CommandManager.FinishAction();

            _fixture.DeleteKey();

            Assert.That(_fixture.Tile.GetDecorations(), Is.EquivalentTo(new[] { other }));
        }

        [Test]
        public void RemoveArea_PreviewsAndRemovesOnlyMatchingObjectsInTheSelectedTilesAndLevel()
        {
            Decoration tree = _fixture.Tile.SetDecoration(_fixture.Data, new Vector2(1, 1), 0, 0, finish: SampleFinish);
            Decoration caveTree = _fixture.AddDecoration(-1, new Vector2(1, 1));
            Decoration outside = _fixture.Map[1, 0].SetDecoration(_fixture.Data, new Vector2(3, 1), 0, 0);
            var bushData = new DecorationData(_fixture.Data.Model, "Bush", "bush", Array.Empty<string[]>(), "bush",
                false, false, false, false, true, null);
            Decoration bush = _fixture.Tile.SetDecoration(bushData, new Vector2(2, 2), 0, 0);
            Decoration crate = _fixture.Tile.SetDecoration(_fixture.CornerData("crate"), Vector2.zero, 0, 0);
            _fixture.Facade.FinishAction();
            _fixture.Symmetry.PlaceVerticalAxis(2);
            var matches = new List<Decoration>();
            var counts = new int[(int)DecorationRemovalFilter.Other + 1];

            CollectAreaMatches(Vector2Int.zero, Vector2Int.zero, DecorationRemovalFilter.Vegetation, matches, counts);

            Assert.That(matches, Is.EquivalentTo(new[] { tree, bush }));
            Assert.That(counts[(int)DecorationRemovalFilter.Trees], Is.EqualTo(1));
            Assert.That(counts[(int)DecorationRemovalFilter.Bushes], Is.EqualTo(1));
            Assert.That(counts[(int)DecorationRemovalFilter.Other], Is.EqualTo(1));
            Assert.That(_fixture.Tile.GetDecorations(), Has.Count.EqualTo(4));
            _fixture.Facade.RemoveSelectedDecorations(matches);
            Assert.That(_fixture.Tile.GetDecorations(), Is.EquivalentTo(new[] { caveTree, crate }));
            Assert.That(_fixture.Map[1, 0].GetDecorations(), Is.EquivalentTo(new[] { outside }));
            _fixture.Map.CommandManager.Undo();
            Assert.That(_fixture.Tile.GetDecorations(), Is.EquivalentTo(new[] { tree, caveTree, bush, crate }));
            Assert.That(tree.Finish, Is.EqualTo(SampleFinish));
            _fixture.Map.CommandManager.Redo();
            Assert.That(_fixture.Tile.GetDecorations(), Is.EquivalentTo(new[] { caveTree, crate }));
        }

        [Test]
        public void RemoveArea_RespectsVisibilityAndIncludesTheOutsideCornerOfTheLastTile()
        {
            Decoration hidden = _fixture.AddDecoration(0, new Vector2(1, 1));
            Decoration corner = _fixture.Map[2, 1].SetDecoration(_fixture.CornerData("corner"), Vector2.zero, 0, 0);
            _fixture.RenderSettings.RenderTrees = false;
            var matches = new List<Decoration>();

            CollectAreaMatches(new Vector2Int(1, 0), Vector2Int.zero,
                DecorationRemovalFilter.Vegetation | DecorationRemovalFilter.Other, matches);

            Assert.That(matches, Is.EquivalentTo(new[] { corner }));
            Assert.That(_fixture.Tile.GetDecorations(), Is.EquivalentTo(new[] { hidden }));
        }

        private void CollectAreaMatches(Vector2Int start, Vector2Int end, DecorationRemovalFilter filter,
            List<Decoration> matches, int[] counts = null)
        {
            typeof(DecorationUpdater).GetMethod("CollectAreaMatches", BindingFlags.Static | BindingFlags.NonPublic)
                .Invoke(null, new object[] { _fixture.Map, start, end, 0, filter, matches, counts });
        }

        [TestCase(-1, 0)]
        [TestCase(0, -1)]
        [TestCase(1, 0)]
        [TestCase(-2, -1)]
        public void LeftClick_AllowsPlacementAtSamePositionOnAnotherLevel(int level, int otherLevel)
        {
            _fixture.TargetLevel(level);
            Decoration other = _fixture.AddDecoration(otherLevel, new Vector2(2, 2));
            _fixture.Map.CommandManager.FinishAction();

            _fixture.MouseButton(MouseButton.Left);
            _fixture.ReleaseMouse();

            Decoration[] objects = _fixture.Tile.GetDecorations().ToArray();
            Assert.That(objects, Has.Length.EqualTo(2));
            Assert.That(objects, Does.Contain(other));
            Assert.That(objects.Single(d => d != other).Level, Is.EqualTo(level));
        }

        [TestCase(-1)]
        [TestCase(0)]
        public void LeftClick_StillRejectsNearbyPlacementOnSameLevel(int level)
        {
            _fixture.TargetLevel(level);
            Decoration existing = _fixture.AddDecoration(level, new Vector2(2.1f, 2));
            _fixture.Map.CommandManager.FinishAction();

            _fixture.MouseButton(MouseButton.Left);
            _fixture.ReleaseMouse();

            Assert.That(_fixture.Tile.GetDecorations(), Is.EquivalentTo(new[] { existing }));
        }

        [Test]
        public void Hover_LevelChangeRemovesPreviousOutlinesAndOutlinesOnlyCurrentLevel()
        {
            Decoration surface = _fixture.AddDecoration(0, new Vector2(2, 2));
            Decoration cave = _fixture.AddDecoration(-1, new Vector2(2, 2));
            _fixture.TargetLevel(-1);
            _fixture.Updater.Tick();
            Assert.That(_fixture.Outlines.GetOutlinedObjectsSnapshot().Single().Renderers,
                Does.Contain(cave.Model.GetComponent<Renderer>()));

            _fixture.TargetLevel(0);
            _fixture.Updater.Tick();
            Assert.That(_fixture.Outlines.GetOutlinedObjectsSnapshot().Single().Renderers,
                Does.Contain(surface.Model.GetComponent<Renderer>()));
        }

        [Test]
        public void WorldBounds_FollowFloorChangesUndoAndModelRotation()
        {
            Decoration item = _fixture.AddPickableDecoration(0);
            _fixture.Map.CommandManager.FinishAction();
            Bounds original = item.WorldBounds;
            _fixture.TargetFloor(0);
            _fixture.Map.CommandManager.FinishAction();
            Assert.That(item.WorldBounds.center.y, Is.EqualTo(original.center.y + 0.25f).Within(0.001f));

            _fixture.Map.CommandManager.Undo();
            Assert.That(item.WorldBounds.center.y, Is.EqualTo(original.center.y).Within(0.001f));
            item.Model.transform.Rotate(0, 90, 0);
            Assert.That(item.WorldBounds.size.x, Is.EqualTo(original.size.z).Within(0.001f));
            Assert.That(item.WorldBounds.size.z, Is.EqualTo(original.size.x).Within(0.001f));
        }

        [TestCase(0, 1)]
        [TestCase(-1, -2)]
        public void HoverTooltip_FollowsEachCamerasVisibleStoreys(int lower, int upper)
        {
            Decoration first = _fixture.AddPickableDecoration(lower);
            Decoration second = _fixture.AddPickableDecoration(upper);
            _fixture.AddPickableDecoration(lower < 0 ? 1 : -2);

            Assert.That(_fixture.HoveredDecoration(lower), Is.SameAs(first));
            Assert.That(_fixture.HoveredDecoration(lower, true), Is.SameAs(second));
            Assert.That(_fixture.HoveredDecoration(lower), Is.SameAs(first));

            second.Model.SetActive(false);
            Assert.That(_fixture.HoveredDecoration(upper), Is.SameAs(first));
            _fixture.RenderSettings.RenderTrees = false;
            _fixture.Tile.Refresh();
            Assert.That(_fixture.HoveredDecoration(upper), Is.Null);
        }

        [Test]
        public void RightClick_HitFloorUsesFloorLevelInsteadOfCameraLevel()
        {
            _fixture.TargetFloor(1);
            Decoration surface = _fixture.AddDecoration(0, new Vector2(2, 2));
            _fixture.AddDecoration(1, new Vector2(2, 2));
            _fixture.Map.CommandManager.FinishAction();

            _fixture.MouseButton(MouseButton.Right);

            Assert.That(_fixture.Tile.GetDecorations(), Is.EquivalentTo(new[] { surface }));
        }

        [TestCase(-1, 0)]
        [TestCase(0, -1)]
        [TestCase(1, 0)]
        [TestCase(-2, -1)]
        public void Facade_OverlapCheckIgnoresOtherLevelsIncludingMirroredTarget(int level, int otherLevel)
        {
            _fixture.Symmetry.PlaceVerticalAxis(2);
            Decoration original = _fixture.AddDecoration(otherLevel, new Vector2(2, 2));
            Decoration mirrored = _fixture.Map[1, 0].SetDecoration(_fixture.Data, new Vector2(2, 2), 0, otherLevel);
            _fixture.Map.CommandManager.FinishAction();

            Decoration placed = _fixture.Facade.SetDecoration(0, 0, _fixture.Data, new Vector2(2, 2), 0, level);
            _fixture.Facade.FinishAction();

            Assert.That(placed, Is.Not.Null);
            Assert.That(_fixture.Tile.GetDecorations(), Does.Contain(original));
            Assert.That(_fixture.Map[1, 0].GetDecorations(), Does.Contain(mirrored));
            Assert.That(_fixture.Map[1, 0].GetDecorations().Count(d => d.Level == level), Is.EqualTo(1));
            _fixture.Map.CommandManager.Undo();
            Assert.That(_fixture.Tile.GetDecorations(), Is.EquivalentTo(new[] { original }));
            Assert.That(_fixture.Map[1, 0].GetDecorations(), Is.EquivalentTo(new[] { mirrored }));
            _fixture.Map.CommandManager.Redo();
            Assert.That(_fixture.Tile.GetDecorations().Count(), Is.EqualTo(2));
            Assert.That(_fixture.Map[1, 0].GetDecorations().Count(), Is.EqualTo(2));
        }

        [TestCase(-1)]
        [TestCase(0)]
        public void Facade_StillRejectsNearbyPlacementOnSameLevel(int level)
        {
            Decoration existing = _fixture.AddDecoration(level, new Vector2(2.1f, 2));

            Decoration placed = _fixture.Facade.SetDecoration(0, 0, _fixture.Data, new Vector2(2, 2), 0, level);

            Assert.That(placed, Is.Null);
            Assert.That(_fixture.Tile.GetDecorations(), Is.EquivalentTo(new[] { existing }));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void Facade_NeighborOverlapBlocksOnlySameLevel(bool sameLevel)
        {
            _fixture.Map[1, 0].SetDecoration(_fixture.Data, new Vector2(0.1f, 2), 0, sameLevel ? -1 : 0);

            Decoration placed = _fixture.Facade.SetDecoration(0, 0, _fixture.Data, new Vector2(3.9f, 2), 0, -1);

            Assert.That(placed == null, Is.EqualTo(sameLevel));
        }

        [TestCase(0.1f, 0)]
        [TestCase(2f, 1)]
        [TestCase(3.9f, 1)]
        public void Facade_CornerOnlySnapsToGameCorner(float localX, int expectedX)
        {
            DecorationData data = _fixture.CornerData("catseye");

            Decoration placed = _fixture.Facade.SetDecoration(0, 0, data, new Vector2(localX, 0.1f), 0, 0);

            Assert.That(placed, Is.Not.Null);
            Assert.That(placed.Tile.X, Is.EqualTo(expectedX));
            Assert.That(placed.Position, Is.EqualTo(Vector2.zero));
        }

        [TestCase(2, 0)]
        [TestCase(0, 1)]
        [TestCase(2, 1)]
        public void Facade_CornerOnlySupportsOuterMapCorner(int x, int y)
        {
            DecorationData data = _fixture.CornerData("catseye");

            Decoration placed = _fixture.Facade.SetDecoration(x, y, data, Vector2.zero, 0, 0);
            _fixture.Facade.FinishAction();

            Assert.That(placed, Is.Not.Null);
            Assert.That(placed.Tile, Is.SameAs(_fixture.Map[x, y]));
            Assert.That(placed.Position, Is.EqualTo(Vector2.zero));
            _fixture.Map.CommandManager.Undo();
            Assert.That(placed.Tile.GetDecorations(), Is.Empty);
            _fixture.Map.CommandManager.Redo();
            Assert.That(placed.Tile.GetDecorations(), Does.Contain(placed));
        }

        [TestCase("catseyeGreen")]
        [TestCase("catseyeBlue")]
        [TestCase("waystone")]
        public void Facade_CornerVariantsShareSlotAcrossAdjacentTiles(string otherId)
        {
            Decoration existing = _fixture.Facade.SetDecoration(0, 0, _fixture.CornerData("catseye"),
                new Vector2(4, 0), 0, 0);

            Decoration duplicate = _fixture.Facade.SetDecoration(1, 0, _fixture.CornerData(otherId), Vector2.zero, 0, 0);

            Assert.That(existing, Is.Not.Null);
            Assert.That(duplicate, Is.Null);
            Assert.That(_fixture.Map[1, 0].GetDecorations().Count(), Is.EqualTo(1));
        }

        [Test]
        public void Updater_CornerMidpointUsesGameTieBreakWithGridDisabled()
        {
            _fixture.SelectDecoration(_fixture.CornerData("catseye"));

            _fixture.MouseButton(MouseButton.Left);
            _fixture.ReleaseMouse();

            Decoration placed = _fixture.Map.Cast<Tile>().SelectMany(tile => tile.GetDecorations()).Single();
            Assert.That(placed.Tile, Is.SameAs(_fixture.Map[1, 1]));
            Assert.That(placed.Position, Is.EqualTo(Vector2.zero));
        }

        [TestCase(7.9f, 0.1f, 2, 0)]
        [TestCase(0.1f, 3.9f, 0, 1)]
        [TestCase(7.9f, 3.9f, 2, 1)]
        public void GridSnap_OuterBoundaryAllowsOnlyCornerObjectsAndKeepsDeletion(float x, float z, int tileX, int tileY)
        {
            Light light = _fixture.EnableGridSnap();
            _fixture.TargetPosition(0, 0, new Vector2(x, z));
            _fixture.MouseButton(MouseButton.Left);
            Assert.That(light.enabled, Is.False);

            _fixture.TargetPosition(0, 0, new Vector2(2, 2));
            _fixture.ReleaseMouse();
            Assert.That(light.enabled, Is.True);
            Assert.That(_fixture.Map.Cast<Tile>().SelectMany(tile => tile.GetDecorations()), Is.Empty);

            _fixture.SelectDecoration(_fixture.CornerData("waystone"));
            _fixture.TargetPosition(0, 0, new Vector2(x, z));
            _fixture.MouseButton(MouseButton.Left);
            Assert.That(light.enabled, Is.True);
            _fixture.ReleaseMouse();
            Tile boundary = _fixture.Map[tileX, tileY];
            Assert.That(boundary.GetDecorations().Single().Position, Is.EqualTo(Vector2.zero));
            Assert.That(light.enabled, Is.False);

            _fixture.SelectDecoration(_fixture.Data);
            _fixture.DeleteKey();
            Assert.That(boundary.GetDecorations(), Is.Empty);
        }

        [Test]
        public void GridSnap_CaveHitRejectsSolidNeighborAndKeepsRightClickOnHitTile()
        {
            Light light = _fixture.EnableGridSnap();
            _fixture.Map[1, 0].Cave.InitializeTerrain(_fixture.Catalog.GetCave("sw"));
            _fixture.AddDecoration(-1, new Vector2(2, 2));
            _fixture.TargetCaveFloor(new Vector2(3.9f, 0.1f));

            _fixture.MouseButton(MouseButton.Left);
            Assert.That(light.enabled, Is.False);
            _fixture.Map[1, 0].Cave.InitializeTerrain(_fixture.Catalog.GetCave("o"));
            _fixture.ReleaseMouse();
            Assert.That(light.enabled, Is.True);
            Assert.That(_fixture.Map[1, 0].GetDecorations(), Is.Empty);

            _fixture.MouseButton(MouseButton.Right);
            Assert.That(_fixture.Tile.GetDecorations(), Is.Empty);
        }

        [TestCase(0, 0)]
        [TestCase(1, 57)]
        [TestCase(-1, 0)]
        [TestCase(-2, 30)]
        public void DockPreviewAndPlacedItemRestOnDeck(int level, int height)
        {
            Light preview = _fixture.EnableGridSnap();
            _fixture.TargetFloor(level, true, dockHeight: height);
            float top = height * 0.1f + 0.25f;

            _fixture.MouseButton(MouseButton.Left);
            Assert.That(preview.transform.position.y, Is.EqualTo(top).Within(0.0001f));
            _fixture.ReleaseMouse();
            Decoration item = _fixture.Tile.GetDecorations().Single();
            Assert.That(item.Level, Is.EqualTo(level));
            Assert.That(item.transform.position.y, Is.EqualTo(top).Within(0.0001f));
        }

        [Test]
        public void RaisedFloorAboveDockUsesItsOwnHeightForObjects()
        {
            _fixture.TargetFloor(0, true, dockHeight: 10);
            _fixture.TargetFloor(1);
            Decoration item = _fixture.AddDecoration(1, new Vector2(2, 2));
            Assert.That(item.transform.position.y, Is.EqualTo(4.25f).Within(0.0001f));
        }

        [TestCase(false, 1)]
        [TestCase(true, 0)]
        public void GridSnap_FloorOrDockPreviewUsesDestinationHeightAndPreservesHitSelection(bool dock, int level)
        {
            Light light = _fixture.EnableGridSnap();
            _fixture.TargetFloor(level, dock, new Vector2(3.9f, 0.1f));
            _fixture.AddDecoration(level, new Vector2(2, 2));

            _fixture.MouseButton(MouseButton.Left);
            Assert.That(light.enabled, Is.True);
            Vector3 preview = light.transform.position;
            _fixture.ReleaseMouse();
            Decoration placed = _fixture.Map[1, 0].GetDecorations().Single();
            Assert.That(placed.Level, Is.EqualTo(level));
            Assert.That(placed.transform.position, Is.EqualTo(preview));
            Assert.That(light.enabled, Is.False);

            _fixture.MouseButton(MouseButton.Right);
            Assert.That(_fixture.Tile.GetDecorations(), Is.Empty);
            Assert.That(_fixture.Map[1, 0].GetDecorations(), Does.Contain(placed));
        }

        [TestCase(0f)]
        [TestCase(0.75f)]
        public void Facade_FixedRotationOverridesInputAndMirroring(float fixedRotation)
        {
            _fixture.Symmetry.PlaceVerticalAxis(2);
            DecorationData data = _fixture.CornerData("catseye", fixedRotation);

            Decoration placed = _fixture.Facade.SetDecoration(0, 0, data, Vector2.zero, 1.2f, 0);

            Assert.That(placed.Rotation, Is.EqualTo(fixedRotation));
            Assert.That(_fixture.Map[2, 0].GetDecorations().Single().Rotation, Is.EqualTo(fixedRotation));
        }

        [TestCase(-1)]
        [TestCase(1)]
        public void Facade_CornerSlotIsIndependentOnSeparateLevels(int otherLevel)
        {
            Decoration surface = _fixture.Facade.SetDecoration(1, 0, _fixture.CornerData("catseye"), Vector2.zero, 0, 0);

            Decoration other = _fixture.Facade.SetDecoration(1, 0, _fixture.CornerData("catseyeGreen"),
                Vector2.zero, 0, otherLevel);

            Assert.That(surface, Is.Not.Null);
            Assert.That(other, Is.Not.Null);
            Assert.That(_fixture.Map[1, 0].GetDecorations().Count(), Is.EqualTo(2));
        }

        [Test]
        public void Facade_OuterCornerRejectsAnotherVariantAndCanBeRemoved()
        {
            Decoration existing = _fixture.Facade.SetDecoration(2, 1, _fixture.CornerData("catseye"), Vector2.zero, 0, 0);

            Decoration duplicate = _fixture.Facade.SetDecoration(2, 1, _fixture.CornerData("catseyeBlue"), Vector2.zero, 0, 0);

            Assert.That(existing, Is.Not.Null);
            Assert.That(duplicate, Is.Null);
            Assert.That(_fixture.Map[2, 1].GetDecorations().Count(), Is.EqualTo(1));
            _fixture.Facade.SetDecoration(2, 1, null, Vector2.zero, 0, 0);
            Assert.That(_fixture.Map[2, 1].GetDecorations(), Is.Empty);
        }

        [Test]
        public void Facade_OrdinaryDecorationKeepsFreePositionAndRotation()
        {
            Vector2 position = new Vector2(1.3f, 2.1f);

            Decoration placed = _fixture.Facade.SetDecoration(0, 0, _fixture.Data, position, 0.8f, 0);

            Assert.That(placed.Position, Is.EqualTo(position));
            Assert.That(placed.Rotation, Is.EqualTo(0.8f));
        }

        [Test]
        public void Updater_FixedRotationIgnoresDragAndKeepsPreviewNorthFacing()
        {
            _fixture.SelectDecoration(_fixture.CornerData("catseye", 0));
            _fixture.MouseButton(MouseButton.Left);

            _fixture.MovePointer(new Vector2(100, 0));
            _fixture.MouseButton(MouseButton.Left);

            Assert.That(_fixture.PreviewRotation, Is.Zero);
            _fixture.ReleaseMouse();
            Decoration placed = _fixture.Map.Cast<Tile>().SelectMany(tile => tile.GetDecorations()).Single();
            Assert.That(placed.Rotation, Is.Zero);
        }
        [TestCase(-1, false)]
        [TestCase(-1, true)]
        [TestCase(0, false)]
        [TestCase(0, true)]
        [TestCase(-2, false)]
        [TestCase(-2, true)]
        public void LoadedFractionalPosition_DeletesThroughInputAndHistory(int level, bool singleObject)
        {
            Tile tile = _fixture.Map[1, 0];
            Decoration loaded = _fixture.LoadDecoration(tile, new Vector2(0.1f, 2), level);
            Decoration other = tile.SetDecoration(_fixture.Data, loaded.Position, 0, level == 0 ? -1 : 0);
            _fixture.Facade.FinishAction();
            _fixture.TargetPosition(level, 1, loaded.Position);

            if (singleObject)
            {
                _fixture.DeleteKey();
            }
            else
            {
                _fixture.MouseButton(MouseButton.Right);
            }

            Assert.That(tile.GetDecorations(), Is.EquivalentTo(new[] { other }));
            _fixture.Map.CommandManager.Undo();
            Assert.That(tile.GetDecorations(), Is.EquivalentTo(new[] { loaded, other }));
            _fixture.Map.CommandManager.Redo();
            Assert.That(tile.GetDecorations(), Is.EquivalentTo(new[] { other }));
            Assert.That(_fixture.Facade.SetDecoration(1, 0, _fixture.Data, loaded.Position, 0, level), Is.Not.Null);
        }

        [TestCase(-1, false)]
        [TestCase(-1, true)]
        [TestCase(0, false)]
        [TestCase(0, true)]
        public void PlacedFractionalPosition_DeletesAfterXmlRoundtrip(int level, bool singleObject)
        {
            Tile tile = _fixture.Map[1, 0];
            _fixture.Facade.SetDecoration(1, 0, _fixture.Data, new Vector2(0.1f, 2), 0, level, finish: SampleFinish);
            _fixture.Facade.FinishAction();
            _fixture.RoundtripDecorations(tile);
            Decoration loaded = tile.GetDecorations().Single();
            Assert.That(loaded.Finish, Is.EqualTo(SampleFinish));
            _fixture.TargetPosition(level, 1, loaded.Position);

            if (singleObject)
            {
                _fixture.DeleteKey();
            }
            else
            {
                _fixture.MouseButton(MouseButton.Right);
            }

            Assert.That(tile.GetDecorations(), Is.Empty);
            _fixture.Map.CommandManager.Undo();
            Assert.That(tile.GetDecorations(), Is.EquivalentTo(new[] { loaded }));
            Assert.That(loaded.Finish, Is.EqualTo(SampleFinish));
            _fixture.Map.CommandManager.Redo();
            Assert.That(tile.GetDecorations(), Is.Empty);
            Assert.That(_fixture.Facade.SetDecoration(1, 0, _fixture.Data, loaded.Position, 0, level), Is.Not.Null);
        }

        [TestCase(-1)]
        [TestCase(0)]
        [TestCase(-2)]
        public void LoadedFractionalPosition_MirroredDeletionUsesStoredKeysAndPreservesNeighbors(int level)
        {
            _fixture.Symmetry.PlaceVerticalAxis(2);
            Tile tile = _fixture.Map[1, 0];
            Decoration loaded = _fixture.LoadDecoration(tile, new Vector2(0.1f, 2), level);
            Decoration nearby = _fixture.Tile.SetDecoration(_fixture.Data, new Vector2(3.8f, 2), 0, level);
            Decoration mirrored = _fixture.LoadDecoration(_fixture.Tile, new Vector2(3.9f, 2), level);
            Decoration other = _fixture.Tile.SetDecoration(_fixture.Data, mirrored.Position, 0, level == 0 ? -1 : 0);
            _fixture.Facade.FinishAction();
            _fixture.TargetPosition(level, 1, loaded.Position);

            _fixture.MouseButton(MouseButton.Right);

            Assert.That(tile.GetDecorations(), Is.Empty);
            Assert.That(_fixture.Tile.GetDecorations(), Is.EquivalentTo(new[] { nearby, other }));
            _fixture.Map.CommandManager.Undo();
            Assert.That(tile.GetDecorations(), Is.EquivalentTo(new[] { loaded }));
            Assert.That(_fixture.Tile.GetDecorations(), Is.EquivalentTo(new[] { nearby, mirrored, other }));
            _fixture.Map.CommandManager.Redo();
            Assert.That(tile.GetDecorations(), Is.Empty);
            Assert.That(_fixture.Tile.GetDecorations(), Is.EquivalentTo(new[] { nearby, other }));
        }

        [Test]
        public void RightClickRemovesBothMirroredObjectsOnTheSameTileAsOneUndoStep()
        {
            _fixture.Symmetry.PlaceVerticalAxis(1);
            _fixture.Facade.SetDecoration(0, 0, _fixture.Data, new Vector2(1, 2), 0, 0, finish: SampleFinish);
            _fixture.Facade.FinishAction();
            Decoration[] original = _fixture.Tile.GetDecorations().ToArray();
            Assert.That(original.Length, Is.EqualTo(2));
            _fixture.Updater.Tick();
            Assert.That(_fixture.Outlines.HasOutlinedObjects, Is.True);
            _fixture.MouseButton(MouseButton.Right);
            Assert.That(_fixture.Outlines.HasOutlinedObjects, Is.False);
            Assert.That(_fixture.Tile.GetDecorations(), Is.Empty);
            _fixture.Map.CommandManager.Undo();
            Assert.That(_fixture.Tile.GetDecorations(), Is.EquivalentTo(original));
            Assert.That(original.All(item => item.Finish == SampleFinish), Is.True);
            _fixture.Map.CommandManager.Redo();
            Assert.That(_fixture.Tile.GetDecorations(), Is.Empty);
        }

        [TestCase(true)]
        [TestCase(false)]
        public void UndoDeletionRestoresFloatingPositionAndFinish(bool singleObject)
        {
            foreach (Tile tile in _fixture.Map) SetField(tile, "surfaceHeight", -30);
            var floating = new DecorationData(_fixture.Data.Model, "Boat", "boat", Array.Empty<string[]>(), "floating",
                false, false, true, false, false, null);
            Decoration boat = _fixture.Facade.SetDecoration(0, 0, floating, new Vector2(2, 2), 0, 0, true, SampleFinish);
            _fixture.Facade.FinishAction();
            Assert.That(boat.transform.position.y, Is.Zero);
            if (singleObject) _fixture.DeleteKey();
            else _fixture.MouseButton(MouseButton.Right);
            Assert.That(_fixture.Tile.GetDecorations(), Is.Empty);

            _fixture.Map.CommandManager.Undo();
            Assert.That(_fixture.Tile.GetDecorations().Single(), Is.SameAs(boat));
            Assert.That(boat.transform.position.y, Is.Zero);
            Assert.That(boat.Finish, Is.EqualTo(SampleFinish));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void LegacyPlacementWithoutFinishLoadsOriginalAndAddsNoAttributes(bool oldExporter)
        {
            if (oldExporter) SetField(_fixture.Map, "<OriginalExporter>k__BackingField", "DeedPlanner 2");
            var document = new XmlDocument();
            document.LoadXml("<object id='object' position='MIDDLE_CENTER' rotation='0.5'/>");
            _fixture.Tile.DeserializeDecoration(document.DocumentElement, 0);
            Decoration loaded = _fixture.Tile.GetDecorations().Single();
            Assert.That(loaded.Position, Is.EqualTo(new Vector2(2, 2)));
            Assert.That(loaded.Rotation, Is.EqualTo(oldExporter ? Mathf.PI - 0.5f : 0.5f).Within(0.0001f));
            Assert.That(loaded.Finish, Is.EqualTo(default(PlacementFinish)));

            XmlElement saved = document.CreateElement("object");
            loaded.Serialize(document, saved);
            Assert.That(saved.GetAttribute("id"), Is.EqualTo("object"));
            Assert.That(saved.HasAttribute("material"), Is.False);
            Assert.That(saved.HasAttribute("dye"), Is.False);
            Assert.That(saved.HasAttribute("dye2"), Is.False);
        }

        [Test]
        public void OuterVertexKeepsLegacyCornerIdAndFinishButSkipsOrdinaryObjects()
        {
            _fixture.Catalog.AddDecoration(_fixture.CornerData("legacyCorner"));
            Tile corner = _fixture.Map[_fixture.Map.Width, _fixture.Map.Height];
            var document = new XmlDocument();
            document.LoadXml("<tile><level value='0'>" +
                "<object id='legacyCorner' position='CORNER' rotation='0' material='custom' dye='0102037F'/>" +
                "<object id='object' x='2' y='2' rotation='0'/>" +
                "</level></tile>");
            corner.DeserializeEntities(document.DocumentElement);
            Decoration loaded = corner.GetDecorations().Single();
            Assert.That(loaded.Finish, Is.EqualTo(new PlacementFinish("custom", new Color32(1, 2, 3, 127), null)));

            XmlElement saved = document.CreateElement("object");
            loaded.Serialize(document, saved);
            Assert.That(saved.GetAttribute("id"), Is.EqualTo("legacyCorner"));
            Assert.That(saved.GetAttribute("material"), Is.EqualTo("custom"));
            Assert.That(saved.GetAttribute("dye"), Is.EqualTo("0102037F"));
            Assert.That(saved.HasAttribute("dye2"), Is.False);
        }

        [TestCase("")]
        [TestCase("123")]
        [TestCase("ZZZZZZ")]
        public void InvalidOrAbsentPrimaryDyePreservesUnknownMaterialAndSecondary(string primary)
        {
            var document = new XmlDocument();
            document.LoadXml("<object id='object' x='1' y='1' rotation='0' material='mod:bronze' dye2='00ff80'/>");
            if (primary.Length != 0) document.DocumentElement.SetAttribute("dye", primary);
            _fixture.Tile.DeserializeDecoration(document.DocumentElement, 0);
            Decoration loaded = _fixture.Tile.GetDecorations().Single();
            Assert.That(loaded.Finish, Is.EqualTo(new PlacementFinish("mod:bronze", null, new Color32(0, 255, 128, 255))));

            XmlElement saved = document.CreateElement("object");
            loaded.Serialize(document, saved);
            Assert.That(saved.GetAttribute("material"), Is.EqualTo("mod:bronze"));
            Assert.That(saved.HasAttribute("dye"), Is.False);
            Assert.That(saved.GetAttribute("dye2"), Is.EqualTo("00FF80"));
        }

        [TestCase(0, false)]
        [TestCase(-1, false)]
        [TestCase(0, true)]
        [TestCase(-1, true)]
        public void BothMirrorAxesCarryFinishThroughPlacementHistoryAndSkipOccupiedSlots(int level, bool occupied)
        {
            _fixture.Symmetry.PlaceVerticalAxis(2);
            _fixture.Symmetry.PlaceHorizontalAxis(1);
            Vector2 position = new Vector2(1, 1);
            Decoration existing = occupied
                ? _fixture.Map[1, 0].SetDecoration(_fixture.Data, new Vector2(3, 3), 0, level)
                : null;
            _fixture.Facade.FinishAction();
            _fixture.Facade.SetDecoration(0, 0, _fixture.Data, position, 0.25f, level, finish: SampleFinish);
            _fixture.Facade.FinishAction();

            Decoration[] placed = _fixture.Map.Cast<Tile>().SelectMany(tile => tile.GetDecorations())
                .Where(item => item != existing).ToArray();
            Assert.That(placed, Has.Length.EqualTo(occupied ? 3 : 4));
            Assert.That(placed.All(item => item.Finish == SampleFinish), Is.True);
            if (occupied) Assert.That(existing.Finish, Is.EqualTo(default(PlacementFinish)));
            _fixture.Map.CommandManager.Undo();
            Assert.That(_fixture.Tile.GetDecorations(), Is.Empty);
            Decoration[] remaining = occupied ? new[] { existing } : Array.Empty<Decoration>();
            Assert.That(_fixture.Map[1, 0].GetDecorations(), Is.EquivalentTo(remaining));
            _fixture.Map.CommandManager.Redo();
            Assert.That(placed.All(item => item.Valid && item.Finish == SampleFinish), Is.True);
        }

        [Test]
        public void PasteDuringResizeKeepsEachLevelsFinishAndPose()
        {
            Vector2 position = new Vector2(0.1f, 2.5f);
            _fixture.Tile.SetDecoration(_fixture.Data, position, 0.25f, 0, finish: SampleFinish);
            _fixture.Tile.SetDecoration(_fixture.Data, position, 0.5f, -1);
            Tile destination = _fixture.Map[1, 0];
            destination.PasteTile(_fixture.Tile);
            Decoration painted = destination.GetDecorations().Single(item => item.Level == 0);
            Decoration original = destination.GetDecorations().Single(item => item.Level == -1);
            Assert.That(painted.Tile, Is.SameAs(destination));
            Assert.That(painted.Finish, Is.EqualTo(SampleFinish));
            Assert.That(painted.Position, Is.EqualTo(position));
            Assert.That(painted.Rotation, Is.EqualTo(0.25f));
            Assert.That(original.Finish, Is.EqualTo(default(PlacementFinish)));
            Assert.That(original.Rotation, Is.EqualTo(0.5f));
        }

        private static void SetField(object target, string name, object value)
        {
            target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).SetValue(target, value);
        }

        private sealed class DecorationFixture : IDisposable
        {
            private readonly GameObject _modelRoot;
            private readonly GameObject _cameraRoot;
            private readonly GameObject _ghost;
            private readonly SharedMaterials _materials;
            private readonly MultiCamera _camera;
            private readonly BoxCollider _overlay;
            private readonly DPInput _input;
            private readonly EditingSettings _settings;
            private readonly Mouse _mouse;
            private readonly Keyboard _keyboard;

            public Map Map { get; }
            public Database Catalog { get; } = new Database();
            public Tile Tile => Map[0, 0];
            public DecorationData Data { get; }
            public MapEditFacade Facade { get; }
            public SymmetrySession Symmetry { get; }
            public DecorationUpdater Updater { get; }
            public OutlineCoordinator Outlines { get; } = new OutlineCoordinator();
            public MapRenderSettings RenderSettings { get; } = new MapRenderSettings();

            public DecorationFixture()
            {
                Map = new GameObject("Decoration level test").AddComponent<Map>();
                SetField(Map, "_mapRenderSettingsRetriever", RenderSettings);
                SetField(Map, "<Ground>k__BackingField", Map.gameObject.AddComponent<GroundMesh>());
                var grid = new MapTileGrid(2, 1);
                SetField(Map, "_tileGrid", grid);
                var solid = new CaveData(null, "Stone", "sw", Array.Empty<string[]>(), true, true, false);
                var open = new CaveData(null, "Open", "o", Array.Empty<string[]>(), false, true, false);
                Catalog.AddCave(solid);
                Catalog.AddCave(open);
                for (int x = 0; x <= 2; x++)
                {
                    for (int y = 0; y <= 1; y++)
                    {
                        var tile = new Tile(Map, x, y, null, Catalog, new CaveDataResolver(Catalog), new GroundResolver(), null);
                        tile.Cave.InitializeHeights(-30, 30);
                        tile.Cave.InitializeTerrain(open);
                        grid.SetTile(x, y, tile);
                    }
                }
                SetField(Map, "_roofCalculator", new MapRoofCalculator(Map));
                SetField(Map, "<Caves>k__BackingField", new CaveMap(2, 1, (x, y) => Map[x, y].Cave, solid));
                SetField(Map, "_dockCollection", new MapDockCollection(Map, null));
                var renderer = new MapLevelRenderer();
                renderer.Initialize(new[] { Root("Surface 0"), Root("Surface 1") },
                    new[] { Root("Cave -1"), Root("Cave -2") }, Root("Surface grid"), Root("Cave grid"), Root("Cave shell"), null, null);
                SetField(Map, "_levelRenderer", renderer);
                Map.CommandManager.ForgetAction();
                var logger = new LoggerSource();
                ModelHandle model = new WurmAssetFacade(logger).GetModel("Decoration level model", 0);
                _modelRoot = new GameObject("Decoration level model root");
                var originalModel = new GameObject("Decoration level model", typeof(MeshRenderer));
                originalModel.transform.SetParent(_modelRoot.transform);
                SetField(model, "_modelRoot", _modelRoot);
                SetField(model, "_originalModel", originalModel);
                Data = new DecorationData(model, "Object", "object", Array.Empty<string[]>(), "tree",
                    false, false, false, true, false, null);
                Catalog.AddDecoration(Data);
                var handler = new MapHandler(null, null, logger);
                var registry = (MapRegistry)typeof(MapHandler).GetField("_registry", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(handler);
                registry.SetMap(Map);
                Symmetry = new SymmetrySession(handler);
                Facade = new MapEditFacade(handler, Symmetry, null, null, null);
                _cameraRoot = new GameObject("Decoration level camera");
                _cameraRoot.SetActive(false);
                _camera = _cameraRoot.AddComponent<MultiCamera>();
                SetField(_camera, "cameraMode", CameraMode.Top);
                SetField(_camera, "_mapHandler", handler);
                var coordinator = _cameraRoot.AddComponent<CameraCoordinator>();
                SetField(coordinator, "_cameras", new[] { _camera });
                GameObject overlay = Root("Overlay").gameObject;
                overlay.AddComponent<OverlayMesh>();
                _overlay = overlay.AddComponent<BoxCollider>();
                _overlay.center = new Vector3(2, 0, 2);
                _overlay.size = new Vector3(4, 0.1f, 4);
                _input = new DPInput();
                _mouse = InputSystem.AddDevice<Mouse>();
                _keyboard = InputSystem.AddDevice<Keyboard>();
                _input.devices = new InputDevice[] { _mouse, _keyboard };
                _input.Enable();
                _materials = ScriptableObject.CreateInstance<SharedMaterials>();
                _settings = DeedPlannerSettings.Create(logger.Create(DeedPlannerSettings.Category), new MemoryStore()).Editing;
                _settings.DecorationSnapToGrid = false;
                Updater = new DecorationUpdater(null, _settings, coordinator, _input, handler, Outlines,
                    _materials, null, logger, null, null, Facade);
                _ghost = new GameObject("Decoration level ghost");
                SetField(Updater, "_selectedDecoration", Data);
                SetField(Updater, "_lastGhostData", Data);
                SetField(Updater, "_ghostObject", _ghost);
                TargetLevel(0);
            }

            public Decoration AddDecoration(int level, Vector2 position) => Tile.SetDecoration(Data, position, 0, level);

            public Decoration AddPickableDecoration(int level)
            {
                Decoration decoration = AddDecoration(level, new Vector2(2, 2));
                decoration.Model.GetComponent<Renderer>().enabled = false;
                GameObject cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
                cube.transform.SetParent(decoration.Model.transform, false);
                cube.transform.localScale = new Vector3(1, 1, 0.5f);
                return decoration;
            }

            public Decoration HoveredDecoration(int level, bool entireMap = false)
            {
                TargetLevel(level);
                using (Map.PrepareForCamera(new MapRenderView(level, entireMap, false)))
                {
                    var ray = new Ray(new Vector3(2, 12, 2), Vector3.down);
                    int mask = LayerMasks.GetMaskForTab(Tab.Objects, level);
                    MethodInfo find = typeof(MultiCamera).GetMethod("FindClosestDecorationToCursor",
                        BindingFlags.Instance | BindingFlags.NonPublic);
                    return (Decoration)find.Invoke(_camera, new object[] { ray, mask });
                }
            }

            public Decoration LoadDecoration(Tile tile, Vector2 position, int level)
            {
                var document = new XmlDocument();
                var element = document.CreateElement("object");
                element.SetAttribute("id", Data.ShortName);
                element.SetAttribute("x", position.x.ToString("R", CultureInfo.InvariantCulture));
                element.SetAttribute("y", position.y.ToString("R", CultureInfo.InvariantCulture));
                element.SetAttribute("rotation", "0");
                tile.DeserializeDecoration(element, level);
                return tile.GetDecorations().Single(d => d.Level == level && d.Position == position);
            }

            public void RoundtripDecorations(Tile tile)
            {
                var document = new XmlDocument();
                var element = document.CreateElement("tile");
                tile.Serialize(document, element);
                foreach (Decoration decoration in tile.GetDecorations())
                {
                    tile.SetDecoration(null, decoration.Position, decoration.Rotation, decoration.Level);
                }
                Facade.FinishAction();
                tile.DeserializeEntities(element);
                Facade.FinishAction();
            }

            public void TargetPosition(int level, int tileX, Vector2 localPosition)
            {
                _overlay.center = new Vector3(tileX * 4f + localPosition.x, 0, localPosition.y);
                TargetLevel(level);
            }

            public float PreviewRotation => _ghost.transform.eulerAngles.y;

            public Light EnableGridSnap()
            {
                _settings.DecorationSnapToGrid = true;
                var light = _ghost.AddComponent<Light>();
                SetField(Updater, "_ghostLight", light);
                return light;
            }

            public DecorationData CornerData(string shortName, float? fixedRotation = null)
            {
                return new DecorationData(Data.Model, shortName, shortName, Array.Empty<string[]>(), "corner",
                    false, true, false, false, false, null, fixedRotation);
            }

            public void SelectDecoration(DecorationData data)
            {
                SetField(Updater, "_selectedDecoration", data);
                SetField(Updater, "_lastGhostData", data);
            }

            public void MovePointer(Vector2 position)
            {
                typeof(MultiCamera).GetProperty(nameof(MultiCamera.MousePosition)).SetValue(_camera, position);
            }

            public void TargetLevel(int level)
            {
                SetField(_camera, "_level", level);
                SetRaycast(_overlay);
            }

            public void TargetFloor(int level, bool dock = false, Vector2? position = null, int dockHeight = 0)
            {
                var floorData = new FloorData(Data.Model, "Floor", "floor", Array.Empty<string[]>(), false, true, null);
                if (dock)
                {
                    var deck = Root("Dock").gameObject.AddComponent<Dock>();
                    DockRealm realm = level < 0 ? DockRealm.Cave : DockRealm.Surface;
                    deck.Initialize(Tile, dockHeight, floorData, null, EntityOrientation.Up, realm, anchorLevel: level);
                    Map.AddDock(deck);
                    SetRaycast(deck.GetComponent<BoxCollider>(), position);
                }
                else
                {
                    Floor floor = Tile.SetFloor(floorData, EntityOrientation.Up, level);
                    SetRaycast(floor.GetComponent<BoxCollider>(), position);
                }
            }

            public void TargetCaveFloor(Vector2 position)
            {
                var chunk = Root("Cave").gameObject.AddComponent<CaveChunk>();
                chunk.Initialize(0, 0, Map.Width, Map.Height, null);
                chunk.RebuildCollider(new CaveTopologyBuilder(Map.Caves, new TextureIndex(), Catalog.GetCave("sw"), Map.Width, Map.Height));
                Physics.SyncTransforms();
                var origin = new Vector3(position.x, -1, position.y);
                Assert.That(chunk.GetComponent<Collider>().Raycast(new Ray(origin, Vector3.down), out RaycastHit hit, 10), Is.True);
                Assert.That(new CaveHitResolver().TryResolve(chunk, hit.triangleIndex, out CaveHit caveHit), Is.True);
                Assert.That(caveHit.Kind, Is.EqualTo(CaveFaceKind.Floor));
                SetField(_camera, "_level", -1);
                typeof(MultiCamera).GetProperty(nameof(MultiCamera.CurrentRaycast)).SetValue(_camera, hit);
                typeof(MultiCamera).GetProperty(nameof(MultiCamera.CurrentCaveHit)).SetValue(_camera, caveHit);
                typeof(MultiCamera).GetProperty(nameof(MultiCamera.HasCurrentCaveHit)).SetValue(_camera, true);
            }

            public void TargetGround()
            {
                SetField(_camera, "_level", 0);
                BoxCollider collider = Map.Ground.gameObject.AddComponent<BoxCollider>();
                collider.center = new Vector3(2, 0, 2);
                collider.size = new Vector3(4, 0.1f, 4);
                SetRaycast(collider);
            }

            private void SetRaycast(BoxCollider collider, Vector2? position = null)
            {
                Physics.SyncTransforms();
                var origin = collider.transform.TransformPoint(collider.center) + Vector3.up * 10f;
                if (position.HasValue) origin = new Vector3(position.Value.x, origin.y, position.Value.y);
                Assert.That(collider.Raycast(new Ray(origin, Vector3.down), out RaycastHit hit, 20f), Is.True);
                typeof(MultiCamera).GetProperty(nameof(MultiCamera.CurrentRaycast)).SetValue(_camera, hit);
            }

            public void MouseButton(MouseButton button)
            {
                InputSystem.QueueStateEvent(_mouse, new MouseState().WithButton(button));
                InputSystem.Update();
                Updater.Tick();
            }

            public void ReleaseMouse()
            {
                InputSystem.QueueStateEvent(_mouse, new MouseState());
                InputSystem.Update();
                Updater.Tick();
            }

            public void DeleteKey()
            {
                InputSystem.QueueStateEvent(_keyboard, new KeyboardState(Key.Delete));
                InputSystem.Update();
                Updater.Tick();
            }

            private Transform Root(string name)
            {
                var root = new GameObject(name).transform;
                root.SetParent(Map.transform);
                return root;
            }

            public void Dispose()
            {
                _input.Disable();
                Object.DestroyImmediate(_input.asset);
                InputSystem.RemoveDevice(_mouse);
                InputSystem.RemoveDevice(_keyboard);
                Object.DestroyImmediate(_ghost);
                Object.DestroyImmediate(_cameraRoot);
                Object.DestroyImmediate(Map.gameObject);
                Object.DestroyImmediate(_modelRoot);
                Object.DestroyImmediate(_materials);
            }
        }

        private sealed class TextureIndex : ICaveTextureIndex
        {
            public int GetIndex(CaveData terrain) => 0;
        }

        private sealed class GroundResolver : IGroundDataResolver
        {
            private readonly GroundData _ground = new GroundData("Grass", "gr", Array.Empty<string[]>(), null, null, false);
            public GroundData Resolve(string shortName) => _ground;
        }

        private sealed class MemoryStore : ISettingsStore
        {
            public bool TryLoad(string key, out string value) { value = null; return false; }
            public void Save(string key, string value) { }
        }
    }
}

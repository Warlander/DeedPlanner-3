using System;
using Warlander.Deedplanner.Editing;
using Warlander.Deedplanner.Persistence;
using System.Collections.Generic;
using System.Globalization;
using System.Xml;
using UnityEngine;
using Warlander.Deedplanner.Bridges;
using Warlander.Deedplanner.Domain.Entities.Caves;
using Warlander.Deedplanner.Domain.Entities.Decorations;
using Warlander.Deedplanner.Docks;
using Warlander.Deedplanner.Domain.Entities.Floors;
using Warlander.Deedplanner.Domain.Entities.Grounds;
using Warlander.Deedplanner.Domain.Entities.Roofs;
using Warlander.Deedplanner.Domain.Summary;
using Warlander.Deedplanner.Domain.Entities.Walls;
using Warlander.Deedplanner.Rendering.Outline;
using Warlander.Deedplanner.Logging;
using Object = UnityEngine.Object;
using Warlander.Deedplanner.Caves;

namespace Warlander.Deedplanner.Domain
{
    public class Tile : IXmlSerializable
    {
        internal const float FloorThickness = 2.5f;

        private readonly IOutlineCoordinator _outlineCoordinator;
        private readonly IDataCatalog _dataCatalog;
        private readonly ICategoryLogger _logger;
        
        private int surfaceHeight = 0;
        private BridgePart surfaceBridgePart;
        private BridgePart caveBridgePart;
        private Dock surfaceDock;
        private Dock caveDock;
        
        public Map Map { get; }
        public int X { get; }
        public int Y { get; }
        private Dictionary<EntityData, LevelEntity> Entities { get; set; }

        public Ground Ground { get; private set; }
        public CaveCell Cave { get; }
        public BridgePart BridgePart => surfaceBridgePart;

        public int SurfaceHeight {
            get => surfaceHeight;
            set {
                if (surfaceHeight != value)
                {
                    if (Map.IsDeserializing)
                    {
                        surfaceHeight = value;
                        Map.Ground.SetSlope(X, Y, value);
                        return;
                    }
                    Map.CommandManager.AddToActionAndExecute(new SurfaceHeightChangeCommand(this, surfaceHeight, value));
                }
            }
        }

        public int CaveHeight {
            get => Cave.FloorHeight;
            set => Map.CaveEditor.SetFloorHeightAtVertex(X, Y, value);
        }

        public int CaveSize {
            get => Cave.Clearance;
            set => Map.CaveEditor.SetClearanceAtVertex(X, Y, value);
        }

        private readonly ICaveDataResolver _caveDataResolver;

        public Tile(Map map, int x, int y, IOutlineCoordinator outlineCoordinator, IDataCatalog dataCatalog,
            ICaveDataResolver caveDataResolver, IGroundDataResolver groundDataResolver, ICategoryLogger logger)
        {
            Map = map;
            X = x;
            Y = y;

            _outlineCoordinator = outlineCoordinator;
            _dataCatalog = dataCatalog;
            _caveDataResolver = caveDataResolver;
            _logger = logger;

            Entities = new Dictionary<EntityData, LevelEntity>();

            Ground = new Ground(this, groundDataResolver.Resolve(null), groundDataResolver);
            Cave = new CaveCell(_dataCatalog.DefaultCaveData);
        }

        public void PasteTile(Tile otherTile)
        {
            SurfaceHeight = otherTile.SurfaceHeight;
            Cave.Initialize(otherTile.Cave.Terrain, otherTile.CaveHeight, otherTile.CaveSize);

            Ground.Data = otherTile.Ground.Data;
            Ground.RoadDirection = otherTile.Ground.RoadDirection;

            foreach (KeyValuePair<EntityData,LevelEntity> pair in otherTile.Entities)
            {
                EntityData data = pair.Key;
                LevelEntity entity = pair.Value;
                PasteEntity(data, entity);
            }

            RefreshSurfaceEntities();
            RefreshCaveEntities();
        }

        internal void ApplyCaveTerrain(CaveData terrain)
        {
            Cave.SetTerrain(terrain);
            RefreshCaveEntities();
            Map.GetRelativeTile(this, 1, 0)?.RefreshCaveEntities();
            Map.GetRelativeTile(this, 0, 1)?.RefreshCaveEntities();
        }

        internal void ApplyCaveFloorHeight(int height)
        {
            int previousHeight = Cave.FloorHeight;
            Cave.SetFloorHeight(height);
            RefreshCaveCornerEntities();
            Map.RecalculateCaveHeight(X, Y, previousHeight);
            Map.RefreshBridgesForCaveHeight(X, Y);
            Map.RefreshDocksForCaveHeight(X, Y);
        }

        internal void ApplyCaveClearance(int clearance)
        {
            Cave.SetClearance(clearance);
            RefreshCaveCornerEntities();
            Map.RefreshDocksForCaveHeight(X, Y);
        }

        private void RefreshCaveCornerEntities()
        {
            RefreshCaveEntities();
            Map.GetRelativeTile(this, -1, 0)?.RefreshCaveEntities();
            Map.GetRelativeTile(this, 0, -1)?.RefreshCaveEntities();
            Map.GetRelativeTile(this, -1, -1)?.RefreshCaveEntities();
        }

        private bool FitsGrid(EntityType type)
        {
            return (X < Map.Width || type.IsVerticalTileBorder()) &&
                   (Y < Map.Height || type.IsHorizontalTileBorder());
        }

        private void PasteEntity(EntityData data, LevelEntity entity)
        {
            if (!FitsGrid(data.Type) && !(entity is Decoration decoration && decoration.Data.CornerOnly))
            {
                return;
            }
            entity.Tile = this;
            Entities[data] = entity;
            Map.AddEntityToMap(entity.gameObject, data.Level);
        }

        public bool ContainsEntity(TileEntity entity)
        {
            foreach (KeyValuePair<EntityData, LevelEntity> pair in Entities)
            {
                EntityData key = pair.Key;
                LevelEntity checkedEntity = pair.Value;
                if (entity == checkedEntity)
                {
                    return true;
                }
            }

            return false;
        }

        public EntityType FindTypeOfEntity(TileEntity entity)
        {
            if (entity == surfaceBridgePart || entity == caveBridgePart)
            {
                return EntityType.BridgePart;
            }

            if (entity == surfaceDock || entity == caveDock)
            {
                return EntityType.Dock;
            }

            foreach (KeyValuePair<EntityData, LevelEntity> pair in Entities)
            {
                EntityData key = pair.Key;
                LevelEntity checkedEntity = pair.Value;
                if (entity == checkedEntity)
                {
                    return key.Type;
                }
            }

            throw new ArgumentException("Entity is not part of the tile");
        }

        public int FindLevelOfEntity(LevelEntity entity)
        {
            foreach (KeyValuePair<EntityData, LevelEntity> pair in Entities)
            {
                EntityData key = pair.Key;
                LevelEntity checkedEntity = pair.Value;
                if (entity == checkedEntity)
                {
                    return key.Level;
                }
            }

            throw new ArgumentException("Entity is not part of the tile");
        }

        public int GetHeightForLevel(int level)
        {
            DockRealm realm = level < 0 ? DockRealm.Cave : DockRealm.Surface;
            Dock cornerDock = Map.GetDockSharingCorner(this, realm);
            if (cornerDock != null)
            {
                int offset = level < 0
                    ? CaveLevel.GetHeightOffset(cornerDock.AnchorLevel)
                    : cornerDock.AnchorLevel * 30;
                return cornerDock.Height - offset;
            }

            return level < 0 ? Cave.FloorHeight : SurfaceHeight;
        }

        public int GetHeightForLevelOnTile(int level)
        {
            DockRealm realm = level < 0 ? DockRealm.Cave : DockRealm.Surface;
            Dock dock = GetDock(realm);
            if (dock != null)
            {
                int offset = level < 0
                    ? CaveLevel.GetHeightOffset(dock.AnchorLevel)
                    : dock.AnchorLevel * 30;
                return dock.Height - offset;
            }

            return level < 0 ? Cave.FloorHeight : SurfaceHeight;
        }

        public int GetAbsoluteHeightForLevel(int level)
        {
            int baseHeight = GetHeightForLevel(level);
            return level < 0 ? CaveLevel.GetAbsoluteHeight(baseHeight, level) : baseHeight + level * 30;
        }

        public int GetAbsoluteHeightForLevelOnTile(int level)
        {
            int baseHeight = GetHeightForLevelOnTile(level);
            return level < 0 ? CaveLevel.GetAbsoluteHeight(baseHeight, level) : baseHeight + level * 30;
        }

        internal float? GetFloorTopHeight(int level)
        {
            Dock dock = GetDock(level < 0 ? DockRealm.Cave : DockRealm.Surface);
            if (dock != null && dock.AnchorLevel == level)
            {
                return dock.Height + FloorThickness;
            }
            if (GetTileContent(level) is Floor)
            {
                return GetAbsoluteHeightForLevelOnTile(level) + FloorThickness;
            }
            return null;
        }

        public Materials CalculateLevelMaterials(int level, TilePart tilePart)
        {
            Materials tileMaterials = new Materials();

            if (level == -1 && tilePart == TilePart.Everything && X < Map.Width && Y < Map.Height &&
                Cave.Terrain.Materials != null)
            {
                tileMaterials.Add(Cave.Terrain.Materials);
            }

            foreach (KeyValuePair<EntityData,LevelEntity> pair in Entities)
            {
                EntityData key = pair.Key;
                if (key.Level != level)
                {
                    continue;
                }

                bool addAlways = tilePart == TilePart.Everything;
                bool addHorizontalWalls = tilePart == TilePart.HorizontalWallOnly && key.Type.IsHorizontalTileBorder();
                bool addVerticalWalls = tilePart == TilePart.VerticalWallOnly && key.Type.IsVerticalTileBorder();

                if (addAlways || addHorizontalWalls || addVerticalWalls)
                {
                    tileMaterials.AddPiece(pair.Value);
                }
            }

            if (tilePart == TilePart.Everything)
            {
                BridgePart bridge = GetBridgePart(level < 0);
                if (bridge != null && bridge.Level == level)
                {
                    tileMaterials.Add(bridge.Materials);
                }
                Dock dock = GetDock(level < 0 ? DockRealm.Cave : DockRealm.Surface);
                if (dock != null && dock.AnchorLevel == level)
                {
                    tileMaterials.Add(dock.Materials);
                }
            }

            return tileMaterials;
        }

        public Materials CalculateTileMaterials(TilePart tilePart)
        {
            return CalculateTileMaterials(tilePart, null);
        }

        public Materials CalculateRealmMaterials(TilePart tilePart, bool cave)
        {
            return CalculateTileMaterials(tilePart, cave);
        }

        private Materials CalculateTileMaterials(TilePart tilePart, bool? cave)
        {
            Materials tileMaterials = new Materials();

            if (tilePart == TilePart.Everything && (!cave.HasValue || cave.Value) &&
                X < Map.Width && Y < Map.Height && Cave.Terrain.Materials != null)
            {
                tileMaterials.Add(Cave.Terrain.Materials);
            }

            foreach (KeyValuePair<EntityData,LevelEntity> pair in Entities)
            {
                EntityData key = pair.Key;
                if (cave.HasValue && key.IsCave != cave.Value)
                {
                    continue;
                }

                bool addAlways = tilePart == TilePart.Everything;
                bool addHorizontalWalls = tilePart == TilePart.HorizontalWallOnly && key.Type.IsHorizontalTileBorder();
                bool addVerticalWalls = tilePart == TilePart.VerticalWallOnly && key.Type.IsVerticalTileBorder();

                if (addAlways || addHorizontalWalls || addVerticalWalls)
                {
                    tileMaterials.AddPiece(pair.Value);
                }
            }
            
            if (tilePart == TilePart.Everything && (!cave.HasValue || !cave.Value))
            {
                if (surfaceBridgePart != null)
                {
                    tileMaterials.Add(surfaceBridgePart.Materials);
                }
                if (surfaceDock != null)
                {
                    tileMaterials.Add(surfaceDock.Materials);
                }
            }

            if (tilePart == TilePart.Everything && (!cave.HasValue || cave.Value))
            {
                if (caveBridgePart != null)
                {
                    tileMaterials.Add(caveBridgePart.Materials);
                }
                if (caveDock != null)
                {
                    tileMaterials.Add(caveDock.Materials);
                }
            }

            return tileMaterials;
        }

        public LevelEntity GetTileContent(int level)
        {
            EntityData entityData = new EntityData(level, EntityType.Floorroof);
            LevelEntity levelEntity;
            Entities.TryGetValue(entityData, out levelEntity);
            return levelEntity;
        }

        internal bool HasCaveContent()
        {
            if (caveBridgePart != null || caveDock != null)
            {
                return true;
            }

            foreach (EntityData entityData in Entities.Keys)
            {
                if (entityData.IsCave)
                {
                    return true;
                }
            }

            return false;
        }

        internal ICaveContentRemoval CreateCaveContentRemoval()
        {
            return new CaveContentRemoval(this);
        }

        public Floor SetFloor(FloorData data, EntityOrientation orientation, int level)
        {
            EntityData entityData = new EntityData(level, EntityType.Floorroof);
            LevelEntity levelEntity;
            Entities.TryGetValue(entityData, out levelEntity);
            Floor currentFloor = levelEntity as Floor;
            Roof currentRoof = levelEntity as Roof;

            bool needsChange = !levelEntity || (currentFloor && (currentFloor.Data != data || currentFloor.Orientation != orientation)) || currentRoof;

            if (data != null && needsChange)
            {
                Floor floor = CreateNewFloor(entityData, data, orientation);
                ApplyEntityChange(entityData, levelEntity, floor);
                return floor;
            }
            if (data == null && levelEntity)
            {
                ApplyEntityChange(entityData, levelEntity, null);
                return null;
            }

            return null;
        }

        private Floor CreateNewFloor(EntityData entity, FloorData data, EntityOrientation orientation)
        {
            GameObject floorObject = new GameObject("Floor " + data.Name, typeof(Floor));
            Floor floor = floorObject.GetComponent<Floor>();
            floor.Initialize(this, data, orientation);
            Map.AddEntityToMap(floorObject, entity.Level);

            return floor;
        }

        public Roof SetRoof(RoofData data, int level)
        {
            EntityData entityData = new EntityData(level, EntityType.Floorroof);
            LevelEntity levelEntity;
            Entities.TryGetValue(entityData, out levelEntity);
            Roof currentRoof = levelEntity as Roof;
            Floor currentFloor = levelEntity as Floor;

            bool needsChange = !levelEntity || (currentRoof && (currentRoof.Data != data)) || currentFloor;

            if (data != null && needsChange)
            {
                Roof roof = CreateNewRoof(entityData, data);
                ApplyEntityChange(entityData, levelEntity, roof);
                return roof;
            }
            if (data == null && levelEntity)
            {
                ApplyEntityChange(entityData, levelEntity, null);
                return null;
            }

            return null;
        }

        private Roof CreateNewRoof(EntityData entity, RoofData data)
        {
            GameObject roofObject = new GameObject("Roof " + data.Name, typeof(Roof));
            Roof roof = roofObject.GetComponent<Roof>();
            roof.Initialize(this, data);

            Entities[entity] = roof;
            Map.AddEntityToMap(roofObject, entity.Level);

            return roof;
        }

        public Wall GetVerticalHouseWall(int level)
        {
            Wall wall = GetVerticalWall(level);
            if (!wall)
            {
                return null;
            }

            if (!wall.Data.HouseWall)
            {
                return null;
            }

            return wall;
        }

        public Wall GetVerticalWall(int level)
        {
            EntityData wallEntityData = new EntityData(level, EntityType.Vwall);
            LevelEntity wallEntity;
            Entities.TryGetValue(wallEntityData, out wallEntity);
            Wall currentWall = wallEntity as Wall;

            return currentWall;
        }

        public Wall GetVerticalFence(int level)
        {
            EntityData fenceEntityData = new EntityData(level, EntityType.Vfence);
            LevelEntity fenceEntity;
            Entities.TryGetValue(fenceEntityData, out fenceEntity);
            Wall currentFence = fenceEntity as Wall;

            return currentFence;
        }

        public Wall GetVerticalWallOrFence(int level)
        {
            Wall wall = GetVerticalWall(level);
            if (wall)
            {
                return wall;
            }

            return GetVerticalFence(level);
        }

        private static bool WallNeedsChange(Wall current, WallData data, bool reversed,
            WallSupportSide supportSide, PlacementFinish finish)
        {
            return !current || current.Data != data || current.Reversed != reversed ||
                   current.SupportSide != supportSide || current.Finish != finish;
        }

        public Wall SetVerticalWall(WallData data, bool reversed, int level,
            WallSupportSide supportSide = WallSupportSide.Ground, PlacementFinish finish = default)
        {
            EntityData wallEntityData = new EntityData(level, EntityType.Vwall);
            LevelEntity wallEntity;
            Entities.TryGetValue(wallEntityData, out wallEntity);
            Wall currentWall = wallEntity as Wall;

            EntityData fenceEntityData = new EntityData(level, EntityType.Vfence);
            LevelEntity fenceEntity;
            Entities.TryGetValue(fenceEntityData, out fenceEntity);
            Wall currentFence = fenceEntity as Wall;

            if (data != null)
            {
                bool wallNeedsChange = !data.ArchBuildable && WallNeedsChange(currentWall, data, reversed, supportSide, finish);
                bool fenceNeedsChange = data.ArchBuildable && WallNeedsChange(currentFence, data, reversed, supportSide, finish);
                bool wallNeedsRemoval = (wallNeedsChange && !data.ArchBuildable && currentWall) || (data.ArchBuildable && currentWall && !currentWall.Data.Arch);

                if (wallNeedsChange)
                {
                    Wall wall = CreateNewVerticalWall(wallEntityData, data, reversed, supportSide, finish);
                    ApplyEntityChange(wallEntityData, currentWall, wall);
                    return wall;
                }
                if (fenceNeedsChange)
                {
                    Wall fence = CreateNewVerticalWall(fenceEntityData, data, reversed, supportSide, finish);
                    ApplyEntityChange(fenceEntityData, currentFence, fence);
                    return fence;
                }

                if (wallNeedsRemoval)
                {
                    ApplyEntityChange(wallEntityData, currentWall, null);
                    return null;
                }

            }
            else
            {
                if (currentWall)
                {
                    ApplyEntityChange(wallEntityData, currentWall, null);
                    return null;
                }
                if (currentFence)
                {
                    ApplyEntityChange(fenceEntityData, currentFence, null);
                    return null;
                }
            }

            return null;
        }

        private Wall CreateNewVerticalWall(EntityData entity, WallData data, bool reversed,
            WallSupportSide supportSide, PlacementFinish finish)
        {
            Tile end = Map.GetRelativeTile(this, 0, 1);
            int slopeDifference = supportSide != WallSupportSide.Ground ? 0 : entity.Level < 0
                ? CaveHeight - end.CaveHeight : SurfaceHeight - end.SurfaceHeight;
            GameObject wallObject = new GameObject("Vertical Wall " + data.Name, typeof(Wall));
            Wall wall = wallObject.GetComponent<Wall>();
            wall.Initialize(this, data, reversed, slopeDifference, supportSide, finish);
            wallObject.transform.rotation = Quaternion.Euler(0, 90, 0);

            Entities[entity] = wall;
            Map.AddEntityToMap(wallObject, entity.Level);

            return wall;
        }

        public Wall GetHorizontalHouseWall(int level)
        {
            Wall wall = GetHorizontalWall(level);
            if (!wall)
            {
                return null;
            }

            if (!wall.Data.HouseWall)
            {
                return null;
            }

            return wall;
        }

        public Wall GetHorizontalWall(int level)
        {
            EntityData wallEntityData = new EntityData(level, EntityType.Hwall);
            LevelEntity wallEntity;
            Entities.TryGetValue(wallEntityData, out wallEntity);
            Wall currentWall = wallEntity as Wall;

            return currentWall;
        }

        public Wall GetHorizontalFence(int level)
        {
            EntityData fenceEntityData = new EntityData(level, EntityType.Hfence);
            LevelEntity fenceEntity;
            Entities.TryGetValue(fenceEntityData, out fenceEntity);
            Wall currentFence = fenceEntity as Wall;

            return currentFence;
        }

        public Wall GetHorizontalWallOrFence(int level)
        {
            Wall wall = GetHorizontalWall(level);
            if (wall)
            {
                return wall;
            }

            return GetHorizontalFence(level);
        }

        public Wall SetHorizontalWall(WallData data, bool reversed, int level,
            WallSupportSide supportSide = WallSupportSide.Ground, PlacementFinish finish = default)
        {
            EntityData wallEntityData = new EntityData(level, EntityType.Hwall);
            LevelEntity wallEntity;
            Entities.TryGetValue(wallEntityData, out wallEntity);
            Wall currentWall = wallEntity as Wall;

            EntityData fenceEntityData = new EntityData(level, EntityType.Hfence);
            LevelEntity fenceEntity;
            Entities.TryGetValue(fenceEntityData, out fenceEntity);
            Wall currentFence = fenceEntity as Wall;

            if (data != null)
            {
                bool wallNeedsChange = !data.ArchBuildable && WallNeedsChange(currentWall, data, reversed, supportSide, finish);
                bool fenceNeedsChange = data.ArchBuildable && WallNeedsChange(currentFence, data, reversed, supportSide, finish);
                bool wallNeedsRemoval = (wallNeedsChange && !data.ArchBuildable && currentWall) || (data.ArchBuildable && currentWall && !currentWall.Data.Arch);

                if (wallNeedsChange)
                {
                    Wall wall = CreateNewHorizontalWall(wallEntityData, data, reversed, supportSide, finish);
                    ApplyEntityChange(wallEntityData, currentWall, wall);
                    return wall;
                }
                if (fenceNeedsChange)
                {
                    Wall fence = CreateNewHorizontalWall(fenceEntityData, data, reversed, supportSide, finish);
                    ApplyEntityChange(fenceEntityData, currentFence, fence);
                    return fence;
                }

                if (wallNeedsRemoval)
                {
                    ApplyEntityChange(wallEntityData, currentWall, null);
                    return null;
                }
            }
            else
            {
                if (currentWall)
                {
                    ApplyEntityChange(wallEntityData, currentWall, null);
                    return null;
                }
                if (currentFence)
                {
                    ApplyEntityChange(fenceEntityData, currentFence, null);
                    return null;
                }
            }

            return null;
        }

        private Wall CreateNewHorizontalWall(EntityData entity, WallData data, bool reversed,
            WallSupportSide supportSide, PlacementFinish finish)
        {
            Tile end = Map.GetRelativeTile(this, 1, 0);
            int slopeDifference = supportSide != WallSupportSide.Ground ? 0 : entity.Level < 0
                ? CaveHeight - end.CaveHeight : SurfaceHeight - end.SurfaceHeight;
            GameObject wallObject = new GameObject("Horizontal Wall " + data.Name, typeof(Wall));
            Wall wall = wallObject.GetComponent<Wall>();
            wall.Initialize(this, data, reversed, slopeDifference, supportSide, finish);
            wallObject.transform.rotation = Quaternion.Euler(0, 180, 0);

            Entities[entity] = wall;
            Map.AddEntityToMap(wallObject, entity.Level);

            return wall;
        }

        /// <summary>
        /// Returns decoration on tile center or null if it doesn't exist
        /// </summary>
        public Decoration GetCentralDecoration()
        {
            foreach (LevelEntity tileEntity in Entities.Values)
            {
                if (tileEntity is Decoration decoration && decoration.Data.CenterOnly)
                {
                    return decoration;
                }
            }

            return null;
        }

        public Decoration FindNearbyDecoration(int level, Vector3 position)
        {
            const float minimumGap = 0.25f;
            for (int x = -1; x <= 1; x++)
            {
                for (int y = -1; y <= 1; y++)
                {
                    Tile tile = Map.GetRelativeTile(this, x, y);
                    if (tile == null) continue;
                    foreach (KeyValuePair<EntityData, LevelEntity> entry in tile.Entities)
                    {
                        if (entry.Key.Level != level || entry.Value is not Decoration decoration) continue;
                        Vector3 offset = decoration.transform.position - position;
                        offset.y = 0;
                        if (offset.sqrMagnitude < minimumGap * minimumGap) return decoration;
                    }
                }
            }
            return null;
        }

        public void CollectDecorations(int level, List<Decoration> result)
        {
            foreach (KeyValuePair<EntityData, LevelEntity> entry in Entities)
                if (entry.Key.Level == level && entry.Value is Decoration decoration) result.Add(decoration);
        }

        public IEnumerable<Decoration> GetDecorations()
        {
            List<Decoration> decorations = new List<Decoration>();
            foreach (LevelEntity tileEntity in Entities.Values)
            {
                if (tileEntity is Decoration decoration)
                {
                    decorations.Add(decoration);
                }
            }

            return decorations;
        }

        public Decoration SetDecoration(DecorationData data, Vector2 position, float rotation, int level,
            bool floatOnWater = false, PlacementFinish finish = default)
        {
            if (position.x < 0 || position.x >= 4 || position.y < 0 || position.y >= 4)
            {
                return null;
            }

            FreeformEntityData decorationEntityData = new FreeformEntityData(level, EntityType.Object, position.x, position.y, floatOnWater);
            LevelEntity decorationEntity;
            Entities.TryGetValue(decorationEntityData, out decorationEntity);
            Decoration currentDecoration = decorationEntity as Decoration;
            bool needsChange = !currentDecoration || currentDecoration.Data != data || currentDecoration.Finish != finish ||
                               currentDecoration.Position != position || Math.Abs(currentDecoration.Rotation - rotation) > float.Epsilon;

            if (data != null && needsChange)
            {
                Decoration decoration = CreateNewDecoration(decorationEntityData, data, position, rotation, finish);
                ApplyEntityChange(decorationEntityData, currentDecoration, decoration);
                return decoration;
            }

            if (data == null && currentDecoration)
            {
                if (currentDecoration.Data.Floating != floatOnWater)
                {
                    decorationEntityData = new FreeformEntityData(level, EntityType.Object, position.x, position.y,
                        currentDecoration.Data.Floating);
                }
                ApplyEntityChange(decorationEntityData, currentDecoration, null);
                return null;
            }

            return null;
        }

        private Decoration CreateNewDecoration(FreeformEntityData entity, DecorationData data, Vector2 position,
            float rotation, PlacementFinish finish)
        {
            GameObject decorationObject = new GameObject("Decoration " + data.Name, typeof(Decoration));
            Decoration decoration = decorationObject.GetComponent<Decoration>();
            decoration.Initialize(this, data, position, rotation, finish);
            Entities[entity] = decoration;
            Map.AddEntityToMap(decorationObject, entity.Level);

            return decoration;
        }

        private void ApplyEntityChange(EntityData data, LevelEntity oldEntity, LevelEntity newEntity)
        {
            if (!Map.IsDeserializing)
            {
                Map.CommandManager.AddToActionAndExecute(new TileEntityChangeCommand(this, data, oldEntity, newEntity));
                return;
            }

            Entities.Remove(data);
            if (newEntity)
            {
                Entities[data] = newEntity;
            }
            if (oldEntity)
            {
                oldEntity.gameObject.SetActive(false);
            }
        }

        public void RegisterBridgePart(BridgePart bridgePart, bool cave)
        {
            if (cave)
            {
                caveBridgePart = bridgePart;
            }
            else
            {
                surfaceBridgePart = bridgePart;
            }
            bridgePart.Tile = this;
            bridgePart.transform.SetParent(Map.transform);
        }

        public void UnregisterBridgePart(BridgePart bridgePart)
        {
            if (bridgePart.ParentBridge.IsCave)
            {
                if (caveBridgePart == bridgePart)
                {
                    caveBridgePart = null;
                }
            }
            else if (surfaceBridgePart == bridgePart)
            {
                surfaceBridgePart = null;
            }
        }

        public BridgePart GetBridgePart(bool cave)
        {
            return cave ? caveBridgePart : surfaceBridgePart;
        }

        internal void RegisterDock(Dock newDock)
        {
            if (newDock.Realm == DockRealm.Cave)
            {
                caveDock = newDock;
            }
            else
            {
                surfaceDock = newDock;
            }
            newDock.Tile = this;
            newDock.transform.SetParent(Map.transform);
        }

        internal void UnregisterDock(Dock removedDock)
        {
            if (removedDock.Realm == DockRealm.Cave)
            {
                if (caveDock == removedDock)
                {
                    caveDock = null;
                }
            }
            else if (surfaceDock == removedDock)
            {
                surfaceDock = null;
            }
        }

        public Dock GetDock(DockRealm realm)
        {
            return realm == DockRealm.Cave ? caveDock : surfaceDock;
        }

        public void Serialize(XmlDocument document, XmlElement localRoot)
        {
            localRoot.SetAttribute("x", X.ToString());
            localRoot.SetAttribute("y", Y.ToString());
            localRoot.SetAttribute("height", SurfaceHeight.ToString());

            XmlElement ground = document.CreateElement("ground");
            Ground.Serialize(document, ground);
            localRoot.AppendChild(ground);

            Cave.Serialize(document, localRoot, _caveDataResolver);

            Dictionary<int, XmlElement> levelElements = new Dictionary<int, XmlElement>();
            foreach (KeyValuePair<EntityData, LevelEntity> e in Entities)
            {
                EntityData key = e.Key;
                LevelEntity entity = e.Value;
                int level = key.Level;

                XmlElement levelElement;
                levelElements.TryGetValue(level, out levelElement);
                if (levelElement == null)
                {
                    levelElement = document.CreateElement("level");
                    levelElement.SetAttribute("value", key.Level.ToString());
                    levelElements[key.Level] = levelElement;
                    localRoot.AppendChild(levelElement);
                }

                string elementName = GetEntitySerializedName(key, entity);
                XmlElement element = document.CreateElement(elementName);
                key.Serialize(document, element);
                entity.Serialize(document, element);
                levelElement.AppendChild(element);
            }
        }

        private string GetEntitySerializedName(EntityData key, LevelEntity entity)
        {
            switch (key.Type)
                {
                    case EntityType.Floorroof:
                        return entity.GetType() == typeof(Floor) ? "floor" : "roof";
                    case EntityType.Hwall:
                    case EntityType.Hfence:
                        return "hWall";
                    case EntityType.Vwall:
                    case EntityType.Vfence:
                        return "vWall";
                    case EntityType.Hborder:
                        return "hBorder";
                    case EntityType.Vborder:
                        return "vBorder";
                    case EntityType.Object:
                        return "object";
                    case EntityType.Label:
                        return "label";
                    default:
                        throw new ArgumentException("Invalid entity type for serialization: " + key.Type);
                }
        }

        public void DeserializeHeightmap(XmlElement tileElement)
        {
            SurfaceHeight = (int) Convert.ToSingle(tileElement.GetAttribute("height"), CultureInfo.InvariantCulture);
            Cave.Deserialize(tileElement, _caveDataResolver);
        }

        public void DeserializeEntities(XmlElement tileElement)
        {
            foreach (XmlElement childElement in tileElement)
            {
                string tag = childElement.Name;
                switch (tag)
                {
                    case "ground" when FitsGrid(EntityType.Ground):
                        Ground.Deserialize(childElement);
                        break;
                    case "level":
                        DeserializeLevel(childElement);
                        break;
                }
            }
        }

        private void DeserializeLevel(XmlElement floorElement)
        {
            int level = Convert.ToInt32(floorElement.GetAttribute("value"));

            foreach (XmlElement childElement in floorElement)
            {
                string tag = childElement.Name.ToLowerInvariant();
                switch (tag)
                {
                    case "floor" when FitsGrid(EntityType.Floorroof):
                        DeserializeFloor(childElement, level);
                        break;
                    case "hwall" when FitsGrid(EntityType.Hwall):
                    case "vwall" when FitsGrid(EntityType.Vwall):
                        DeserializeWall(childElement, level);
                        break;
                    case "roof" when FitsGrid(EntityType.Floorroof):
                        DeserializeRoof(childElement, level);
                        break;
                    case "object":
                        DeserializeDecoration(childElement, level);
                        break;
                }
            }
        }

        private void DeserializeFloor(XmlElement element, int level)
        {
            string id = element.GetAttribute("id");
            FloorData data = _dataCatalog.GetFloor(id);
            if (data == null)
            {
                _logger.Warning("Unable to load floor " + id);
                return;
            }

            string orientationString = element.GetAttribute("orientation");
            EntityOrientation orientation = EntityOrientation.Down;
            switch (orientationString.ToUpperInvariant())
            {
                case "UP":
                    orientation = EntityOrientation.Up;
                    break;
                case "LEFT":
                    orientation = EntityOrientation.Left;
                    break;
                case "DOWN":
                    orientation = EntityOrientation.Down;
                    break;
                case "RIGHT":
                    orientation = EntityOrientation.Right;
                    break;
            }

            SetFloor(data, orientation, level);
        }

        private void DeserializeWall(XmlElement element, int level)
        {
            string id = element.GetAttribute("id");
            WallData data = _dataCatalog.GetWall(id);
            if (data == null)
            {
                _logger.Warning("Unable to load wall " + id);
                return;
            }

            bool horizontal = (element.Name.Equals("hWall", StringComparison.OrdinalIgnoreCase));
            bool reversed = element.GetAttribute("reversed").Equals("true", StringComparison.OrdinalIgnoreCase);
            Enum.TryParse(element.GetAttribute("supportSide"), out WallSupportSide supportSide);
            if (data.Arch && !Map.OriginalExporter.Contains("DeedPlanner 2") && Map.OriginalExporterVersion != null && Map.OriginalExporterVersion.CompareTo(new Version("3.1.2")) < 0)
            {
                reversed = !reversed;
            }

            PlacementFinish finish = PlacementFinishXml.Read(element);
            if (horizontal)
            {
                SetHorizontalWall(data, reversed, level, supportSide, finish);
            }
            else
            {
                SetVerticalWall(data, reversed, level, supportSide, finish);
            }
        }

        private void DeserializeRoof(XmlElement element, int level)
        {
            string id = element.GetAttribute("id");
            RoofData data = _dataCatalog.GetRoof(id);
            if (data == null)
            {
                _logger.Warning("Unable to load roof " + id);
                return;
            }

            SetRoof(data, level);
        }

        public void DeserializeDecoration(XmlElement element, int level)
        {
            string id = element.GetAttribute("id");
            string positionString = element.GetAttribute("position");
            string rotationString = element.GetAttribute("rotation");
            string xString = element.GetAttribute("x");
            string yString = element.GetAttribute("y");

            DecorationData data = _dataCatalog.GetDecoration(id);
            if (!FitsGrid(EntityType.Object) && data?.CornerOnly != true)
            {
                return;
            }
            if (data == null)
            {
                _logger.Warning("Unable to load decoration " + id);
                return;
            }

            Vector2 position;
            if (string.IsNullOrEmpty(xString) || string.IsNullOrEmpty(yString))
            {
                position = DecorationPositionUtils.ParseDecorationPositionEnum(positionString);
            }
            else
            {
                float x = float.Parse(xString, CultureInfo.InvariantCulture);
                float y = float.Parse(yString, CultureInfo.InvariantCulture);
                position = new Vector2(x, y);
            }

            float rotation = float.Parse(rotationString, CultureInfo.InvariantCulture);
            if (Map.OriginalExporter.Contains("DeedPlanner 2"))
            {
                rotation = -rotation + 180 * Mathf.Deg2Rad;
            }

            Decoration decoration = SetDecoration(data, position, rotation, level, data.Floating,
                PlacementFinishXml.Read(element));
            if (decoration == null)
            {
                _logger.Warning("Decoration position out of bounds at X: " + position.x + ", Y: " + position.y);
            }
        }

        public void Refresh()
        {
            RefreshSurfaceEntities();
            RefreshCaveEntities();
        }

        private void RefreshSurfaceEntities()
        {
            foreach (KeyValuePair<EntityData, LevelEntity> pair in Entities)
            {
                EntityData data = pair.Key;
                if (data.Level < 0)
                {
                    continue;
                }
                LevelEntity levelEntity = pair.Value;
                RefreshEntity(data, levelEntity);
            }
        }

        private void RefreshCaveEntities()
        {
            foreach (KeyValuePair<EntityData, LevelEntity> pair in Entities)
            {
                EntityData data = pair.Key;
                if (data.Level >= 0)
                {
                    continue;
                }
                LevelEntity levelEntity = pair.Value;
                bool exposed = !Cave.IsSolid
                    || (data.Type == EntityType.Hwall || data.Type == EntityType.Hfence) && Map.Caves.IsOpen(X, Y - 1)
                    || (data.Type == EntityType.Vwall || data.Type == EntityType.Vfence) && Map.Caves.IsOpen(X - 1, Y);
                levelEntity.gameObject.SetActive(exposed);
                if (!exposed)
                {
                    continue;
                }
                RefreshEntity(data, levelEntity);
            }
        }

        private void RefreshEntity(EntityData data, LevelEntity entity)
        {
            if (entity is Wall wall)
            {
                wall.RefreshHeight(data.Level, data.Type == EntityType.Hfence || data.Type == EntityType.Hwall);
            }
            else
            {
                data.Apply(this, entity.transform);
            }

            if (entity is Decoration decoration)
            {
                CheckDecorationRendering(decoration);
            }
        }

        private void CheckDecorationRendering(Decoration decoration)
        {
            bool renderDecorations = Map.RenderDecorations;
            bool renderTrees = !decoration.Data.Tree || Map.RenderTrees;
            bool renderBushes = !decoration.Data.Bush || Map.RenderBushes;
            bool renderShips = !decoration.Data.Floating || Map.RenderShips;

            bool shouldRender = renderDecorations && renderTrees && renderBushes && renderShips;

            decoration.gameObject.SetActive(shouldRender);
        }

        private sealed class CaveContentRemoval : ICaveContentRemoval
        {
            private readonly Tile _tile;
            private readonly EntityData[] _data;
            private readonly LevelEntity[] _entities;
            private readonly Bridge _bridge;
            private readonly Dock _dock;

            public CaveContentRemoval(Tile tile)
            {
                _tile = tile;
                var data = new List<EntityData>();
                var entities = new List<LevelEntity>();
                foreach (KeyValuePair<EntityData, LevelEntity> pair in tile.Entities)
                {
                    if (pair.Key.IsCave)
                    {
                        data.Add(pair.Key);
                        entities.Add(pair.Value);
                    }
                }

                _data = data.ToArray();
                _entities = entities.ToArray();
                _bridge = tile.caveBridgePart != null ? tile.caveBridgePart.ParentBridge : null;
                _dock = tile.caveDock;
            }

            public void Remove()
            {
                for (int i = 0; i < _data.Length; i++)
                {
                    _tile.Entities.Remove(_data[i]);
                    if (_entities[i])
                    {
                        _entities[i].gameObject.SetActive(false);
                    }
                }

                if (_bridge != null)
                {
                    _tile.Map.RemoveBridge(_bridge);
                }
                if (_dock != null)
                {
                    _tile.Map.RemoveDock(_dock);
                }

                Refresh();
            }

            public void Restore()
            {
                for (int i = 0; i < _data.Length; i++)
                {
                    _tile.Entities[_data[i]] = _entities[i];
                    if (_entities[i])
                    {
                        _entities[i].gameObject.SetActive(true);
                    }
                }

                if (_bridge != null)
                {
                    _tile.Map.AddBridge(_bridge);
                }
                if (_dock != null)
                {
                    _tile.Map.AddDock(_dock);
                }

                Refresh();
            }

            public void DestroyRemoved()
            {
                foreach (LevelEntity entity in _entities)
                {
                    if (entity)
                    {
                        Object.Destroy(entity.gameObject);
                    }
                }
                _bridge?.Destroy();
                if (_dock)
                {
                    Object.Destroy(_dock.gameObject);
                }
            }

            private void Refresh()
            {
                bool recalculateRoofs = false;
                foreach (EntityData data in _data)
                {
                    switch (data.Type)
                    {
                        case EntityType.Vwall:
                        case EntityType.Vfence:
                            _tile.Map.RefreshDocksForWallChange(_tile.X, _tile.Y, true);
                            break;
                        case EntityType.Hwall:
                        case EntityType.Hfence:
                            _tile.Map.RefreshDocksForWallChange(_tile.X, _tile.Y, false);
                            break;
                        case EntityType.Floorroof:
                            recalculateRoofs = true;
                            _tile.Map.RefreshForFloorChange(_tile, data.IsCave);
                            break;
                    }
                }

                _tile.RefreshCaveEntities();
                if (recalculateRoofs)
                {
                    _tile.Map.RecalculateRoofs();
                }
            }
        }

        private class TileEntityChangeCommand : IReversibleCommand
        {
            private readonly Tile tile;
            private readonly EntityData data;

            private readonly LevelEntity oldEntity;
            private readonly LevelEntity newEntity;

            public TileEntityChangeCommand(Tile tile, EntityData data, LevelEntity oldEntity, LevelEntity newEntity)
            {
                this.tile = tile;
                this.data = data;
                this.oldEntity = oldEntity;
                this.newEntity = newEntity;
            }

            public void Execute()
            {
                tile.Entities.Remove(data);
                if (newEntity)
                {
                    tile.Entities[data] = newEntity;
                }

                if (oldEntity)
                {
                    oldEntity.gameObject.SetActive(false);
                }

                if (newEntity)
                {
                    newEntity.gameObject.SetActive(true);
                }

                if (data.IsSurface)
                {
                    tile.RefreshSurfaceEntities();
                }
                else
                {
                    tile.RefreshCaveEntities();
                }

                if (data.Type == EntityType.Floorroof)
                {
                    tile.Map.RecalculateRoofs();
                }

                RefreshSupportsForEntityChange();
            }

            public void Undo()
            {
                tile.Entities.Remove(data);
                if (oldEntity)
                {
                    tile.Entities[data] = oldEntity;
                }

                if (oldEntity)
                {
                    oldEntity.gameObject.SetActive(true);
                }

                if (newEntity)
                {
                    newEntity.gameObject.SetActive(false);
                }

                if (data.IsSurface)
                {
                    tile.RefreshSurfaceEntities();
                }
                else
                {
                    tile.RefreshCaveEntities();
                }

                if (data.Type == EntityType.Floorroof)
                {
                    tile.Map.RecalculateRoofs();
                }

                RefreshSupportsForEntityChange();
            }

            private void RefreshSupportsForEntityChange()
            {
                switch (data.Type)
                {
                    case EntityType.Vwall:
                    case EntityType.Vfence:
                        tile.Map.RefreshDocksForWallChange(tile.X, tile.Y, true);
                        break;
                    case EntityType.Hwall:
                    case EntityType.Hfence:
                        tile.Map.RefreshDocksForWallChange(tile.X, tile.Y, false);
                        break;
                    case EntityType.Floorroof:
                        tile.Map.RefreshForFloorChange(tile, data.IsCave);
                        break;
                }
            }

            public void DisposeUndo()
            {
                if (oldEntity)
                {
                    Object.Destroy(oldEntity.gameObject);
                }

            }

            public void DisposeRedo()
            {
                if (newEntity)
                {
                    Object.Destroy(newEntity.gameObject);
                }
            }
        }

        private class SurfaceHeightChangeCommand : IReversibleCommand
        {
            private readonly Tile tile;

            private readonly int oldHeight;
            private readonly int newHeight;

            public SurfaceHeightChangeCommand(Tile tile, int oldHeight, int newHeight)
            {
                this.tile = tile;
                this.oldHeight = oldHeight;
                this.newHeight = newHeight;
            }

            public void Execute()
            {
                tile.surfaceHeight = newHeight;
                Refresh(oldHeight);
            }

            public void Undo()
            {
                tile.surfaceHeight = oldHeight;
                Refresh(newHeight);
            }

            private void Refresh(int previousHeight)
            {
                tile.Map.Ground.SetSlope(tile.X, tile.Y, tile.surfaceHeight);
                tile.RefreshSurfaceEntities();
                tile.Map.GetRelativeTile(tile, -1, 0)?.RefreshSurfaceEntities();
                tile.Map.GetRelativeTile(tile, 0, -1)?.RefreshSurfaceEntities();
                tile.Map.GetRelativeTile(tile, -1, -1)?.RefreshSurfaceEntities();

                tile.Map.RecalculateSurfaceHeight(tile.X, tile.Y, previousHeight);
                tile.Map.RefreshBridgesForSurfaceHeight(tile.X, tile.Y);
                tile.Map.RefreshDocksForSurfaceHeight(tile.X, tile.Y);
            }

            public void DisposeUndo()
            {
                // no operation needed
            }

            public void DisposeRedo()
            {
                // no operation needed
            }
        }
    }
}

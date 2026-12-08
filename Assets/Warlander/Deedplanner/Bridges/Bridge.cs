using System;
using Warlander.Deedplanner.Domain;
using Warlander.Deedplanner.Persistence;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Xml;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem.Utilities;
using Warlander.Deedplanner.Rendering.Outline;
using Warlander.Deedplanner.Caves;
using Warlander.Deedplanner.Logging;

namespace Warlander.Deedplanner.Bridges
{
    public class Bridge : IXmlSerializable
    {
        public BridgeData Data { get; private set; }

        public BridgeType Type => bridgeType;
        public int AdditionalData => additionalData;
        public int Width => (verticalOrientation ? Mathf.Abs(secondX - firstX) : Mathf.Abs(secondY - firstY)) + 1;
        public int LowerLevel => Mathf.Min(firstLevel, secondLevel);
        public int HigherLevel => Mathf.Max(firstLevel, secondLevel);
        public bool IsCave => !surfaced;
        public Vector2Int FirstTile => new Vector2Int(firstX, firstY);
        public Vector2Int SecondTile => new Vector2Int(secondX, secondY);

        public event Action Rebuilt;

        private readonly IOutlineCoordinator _outlineCoordinator;
        private readonly ICategoryLogger _logger;
        private readonly BridgePavementSerializer _pavementSerializer;

        private BridgePartType[] segments;
        private readonly int firstLevel;
        private readonly int firstX;
        private readonly int firstY;
        private readonly int secondLevel;
        private readonly int secondX;
        private readonly int secondY;
        private int additionalData;
        private readonly bool verticalOrientation;
        private readonly bool surfaced;
        private BridgeType bridgeType;
        private bool[] _rememberedFlatSupports;
        private int? _rememberedArchSteepness;

        private List<BridgePart> bridgeParts = new List<BridgePart>();
        private readonly List<BridgePart> segmentParts = new List<BridgePart>();
        private readonly MaterialPropertyBlock _opacityMergeBlock = new MaterialPropertyBlock();
        private bool _attached;

        public IReadOnlyList<BridgePart> Parts => bridgeParts;
        
        public Bridge(Map map, XmlElement element, IDataCatalog dataCatalog,
            IOutlineCoordinator outlineCoordinator, ICategoryLogger logger)
        {
            _outlineCoordinator = outlineCoordinator;
            _logger = logger;
            _pavementSerializer = new BridgePavementSerializer(dataCatalog, logger);

            string dataString = element.GetAttribute("data");
            Data = dataCatalog.GetBridge(dataString);

            segments = BridgePartTypeUtils.DecodeSegments(element.InnerText);
            firstLevel = int.Parse(element.GetAttribute("firstFloor"));
            firstX = int.Parse(element.GetAttribute("firstX"));
            firstY = int.Parse(element.GetAttribute("firstY"));
            secondLevel = int.Parse(element.GetAttribute("secondFloor"));
            secondX = int.Parse(element.GetAttribute("secondX"));
            secondY = int.Parse(element.GetAttribute("secondY"));
            additionalData = int.Parse(element.GetAttribute("sag"));
            verticalOrientation = bool.Parse(element.GetAttribute("orientation"));
            if (element.HasAttribute("surfaced"))
            {
                surfaced = bool.Parse(element.GetAttribute("surfaced"));
            }
            else
            {
                surfaced = true;
            }

            string typeString = element.GetAttribute("type");
            bool typeParseSuccess = Enum.TryParse(typeString, true, out BridgeType type);

            if (typeParseSuccess)
            {
                bridgeType = type;
            }
            else
            {
                _logger.Error($"Bridge type enum parsing fail, type: {typeString}");
            }

            int requiredSegments = (verticalOrientation
                ? Mathf.Abs(secondY - firstY) : Mathf.Abs(secondX - firstX)) + 1;
            if (segments.Length < requiredSegments)
            {
                throw new FormatException($"Bridge segments data too short: {segments.Length}, expected at least {requiredSegments}");
            }

            BridgePavementData[,] pavements = null;
            if (element.HasAttribute("paving"))
            {
                pavements = _pavementSerializer.Decode(element.GetAttribute("paving"),
                    segments.Length, GetBridgeWidth());
            }

            ConstructBridge(map, pavements);
        }

        /// <summary>
        /// Constructor used for moving (previously) existing bridges around the map.
        /// </summary>
        public Bridge(Map map, Bridge originalBridge, Vector2Int tileShift, IDataCatalog dataCatalog,
            IOutlineCoordinator outlineCoordinator, ICategoryLogger logger)
        {
            _outlineCoordinator = outlineCoordinator;
            _logger = logger;
            _pavementSerializer = new BridgePavementSerializer(dataCatalog, logger);

            Data = originalBridge.Data;

            segments = (BridgePartType[])originalBridge.segments.Clone();
            BridgePavementData[,] pavements = CapturePavements(originalBridge.bridgeParts, segments.Length);
            firstLevel = originalBridge.firstLevel;
            firstX = originalBridge.firstX + tileShift.x;
            firstY = originalBridge.firstY + tileShift.y;
            secondLevel = originalBridge.secondLevel;
            secondX = originalBridge.secondX + tileShift.x;
            secondY = originalBridge.secondY + tileShift.y;
            additionalData = originalBridge.additionalData;
            verticalOrientation = originalBridge.verticalOrientation;
            surfaced = originalBridge.surfaced;
            bridgeType = originalBridge.bridgeType;
            _rememberedFlatSupports = originalBridge._rememberedFlatSupports == null
                ? null : (bool[])originalBridge._rememberedFlatSupports.Clone();
            _rememberedArchSteepness = originalBridge._rememberedArchSteepness;

            ConstructBridge(map, pavements);
        }

        /// <summary>
        /// Constructor used for runtime bridge creation from the Bridges tab.
        /// </summary>
        public Bridge(Map map, TileCoords start, TileCoords end, BridgeData data,
            BridgeType type, int additionalData, string segments, IDataCatalog dataCatalog,
            IOutlineCoordinator outlineCoordinator, ICategoryLogger logger)
        {
            _outlineCoordinator = outlineCoordinator;
            _logger = logger;
            _pavementSerializer = new BridgePavementSerializer(dataCatalog, logger);

            Data = data;
            this.segments = BridgePartTypeUtils.DecodeSegments(segments);
            this.additionalData = additionalData;
            bridgeType = type;
            surfaced = start.Level >= 0;

            int minX = Mathf.Min(start.X, end.X);
            int maxX = Mathf.Max(start.X, end.X);
            int minY = Mathf.Min(start.Y, end.Y);
            int maxY = Mathf.Max(start.Y, end.Y);

            if (maxY - minY > maxX - minX)
            {
                verticalOrientation = true;
                minY += 1;
                maxY -= 1;
            }
            else
            {
                verticalOrientation = false;
                minX += 1;
                maxX -= 1;
            }

            firstLevel = start.Level;
            firstX = minX;
            firstY = minY;
            secondLevel = end.Level;
            secondX = maxX;
            secondY = maxY;

            ConstructBridge(map, null);
        }

        private static BridgePavementData[,] CapturePavements(List<BridgePart> parts, int segmentCount)
        {
            int laneCount = 0;
            foreach (BridgePart part in parts)
            {
                laneCount = Mathf.Max(laneCount, part.LaneIndex + 1);
            }

            BridgePavementData[,] pavements = new BridgePavementData[segmentCount, laneCount];
            foreach (BridgePart part in parts)
            {
                if (part.SegmentIndex < segmentCount)
                {
                    pavements[part.SegmentIndex, part.LaneIndex] = part.Pavement;
                }
            }

            return pavements;
        }

        private int GetBridgeWidth()
        {
            int width = (verticalOrientation
                ? Mathf.Abs(secondX - firstX) : Mathf.Abs(secondY - firstY)) + 1;
            return Mathf.Min(width, Data.MaxWidth);
        }

        private void ConstructBridge(Map map, BridgePavementData[,] pavements)
        {
            if (bridgeParts.Count != 0)
            {
                _logger.Error("Bridge already exists, aborting construction");
                return;
            }

            int startX = Mathf.Min(firstX, secondX);
            int endX = Mathf.Max(firstX, secondX);
            int startY = Mathf.Min(firstY, secondY);
            int endY = Mathf.Max(firstY, secondY);
            
            // if (verticalOrientation) {
            //     startY += 1;
            //     endY -= 1;
            // }
            // else {
            //     startX += 1;
            //     endX -= 1;
            // }
            
            int maxWidth = Data.MaxWidth;
            int bridgeWidth = (verticalOrientation ? endX - startX : endY - startY) + 1;
            if (maxWidth < bridgeWidth) {
                _logger.Error($"Impossible bridge: requested width {bridgeWidth}, max possible: {maxWidth}");
                return;
            }

            IBridgeType bridgeTypeCalc = GetTypeForBridge(bridgeType);

            // Length axis only - max of both spans overestimates for bridges wider than long.
            int bridgeLength = (verticalOrientation ? endY - startY : endX - startX) + 2;
            int startHeight = GetAbsoluteHeight(map[startX, startY], firstLevel);
            int endHeight = GetAbsoluteHeight(map[endX + 1, endY + 1], secondLevel);
            float heightStep = (float)(endHeight - startHeight) / (bridgeLength - 1);
        
            for (int x = startX; x <= endX; x++) {
                for (int y = startY; y <= endY; y++) {
                    int currentSegment = verticalOrientation ? y - startY : x - startX;
                    int currentLane = verticalOrientation ? x - startX : y - startY;
                    float totalHeight = CalculateHeightAtPoint(currentSegment, bridgeTypeCalc, bridgeLength,
                        startHeight, endHeight, heightStep);
                    float totalHeightAfter = CalculateHeightAtPoint(currentSegment + 1, bridgeTypeCalc, bridgeLength,
                        startHeight, endHeight, heightStep);
                    int delta = Mathf.RoundToInt(totalHeightAfter - totalHeight);
                    BridgePartType segment = segments[currentSegment];
                    BridgePartSide side = GetPartSide(startX, startY, endX, endY, x, y, verticalOrientation);
                    EntityOrientation orientation = GetPartOrientation(verticalOrientation, currentSegment);

                    GameObject bridgePartObject = new GameObject("Bridge Part " + Data.Name, typeof(BridgePart));
                    BridgePart bridgePart = bridgePartObject.GetComponent<BridgePart>();
                    map[x, y].RegisterBridgePart(bridgePart, IsCave);
                    int partLevel = GetLevelAtSegment(currentSegment, bridgeLength);
                    bridgePart.Initialise(this, segment, side, orientation, x, y, totalHeight, delta,
                        currentSegment, currentLane, partLevel);
                    if (pavements != null)
                    {
                        bridgePart.SetPavement(pavements[currentSegment, currentLane]);
                    }

                    bridgeParts.Add(bridgePart);
                    if (segmentParts.Count == currentSegment)
                    {
                        segmentParts.Add(bridgePart);
                    }
                }
            }

            _attached = true;
        }

        private float CalculateHeightAtPoint(int segment, IBridgeType bridgeTypeCalc, int bridgeLength,
            int startHeight, int endHeight, float heightStep)
        {
            if (segment < 0)
            {
                return startHeight;
            }
            if (segment >= bridgeLength)
            {
                return endHeight;
            }
            
            float currentHeight = startHeight + heightStep * segment;
            float currentExtraData = bridgeTypeCalc.CalculateAddedHeight(segment, bridgeLength,
                startHeight, endHeight, additionalData);
            float totalHeight = currentHeight + currentExtraData;
            return totalHeight;
        }

        private int GetLevelAtSegment(int segment, int bridgeLength)
        {
            float progress = bridgeLength <= 1 ? 0f : (float)segment / (bridgeLength - 1);
            if (!IsCave)
            {
                return Mathf.RoundToInt(Mathf.Lerp(firstLevel, secondLevel, progress));
            }

            int firstStorey = CaveLevel.GetStoreyIndex(firstLevel);
            int secondStorey = CaveLevel.GetStoreyIndex(secondLevel);
            int storey = Mathf.RoundToInt(Mathf.Lerp(firstStorey, secondStorey, progress));
            return -storey - 1;
        }
        
        private int GetAbsoluteHeight(Tile tile, int level) 
        {
            int baseHeight = tile.GetAbsoluteHeightForLevel(level);
            int buildingLevel = level >= 0 ? level : CaveLevel.GetStoreyIndex(level);
            if (buildingLevel > 0)
            {
                // Tiny bit of extra height for levels above ground level to account for height of the level.
                baseHeight += 3;
            }
            
            return baseHeight;
        }
        
        private BridgePartSide GetPartSide(int startX, int startY, int endX, int endY, int x, int y, bool isVertical) {
            if (isVertical ? startX == endX : startY == endY) {
                return BridgePartSide.NARROW;
            }

            if ((startX == x && isVertical) || (startY == y && !isVertical)) {
                return BridgePartSide.RIGHT;
            }
            else if ((endX == x && isVertical) || (endY == y && !isVertical)) {
                return BridgePartSide.LEFT;
            }
            else {
                return BridgePartSide.CENTER;
            }
        }
    
        private EntityOrientation GetPartOrientation(bool isVertical, int segment) {
            int dist = 1;
            while (true) {
                BridgePartType previousSegment = segment - dist < 0 ? BridgePartType.Support : segments[segment - dist];
                BridgePartType nextSegment = segment + dist >= segments.Length ? BridgePartType.Support : segments[segment + dist];

                if (isVertical) {
                    if (nextSegment == BridgePartType.Support) {
                        return EntityOrientation.Up;
                    }
                    else if (previousSegment == BridgePartType.Support) {
                        return EntityOrientation.Down;
                    }
                }
                else {
                    if (nextSegment == BridgePartType.Support) {
                        return EntityOrientation.Right;
                    }
                    else if (previousSegment == BridgePartType.Support) {
                        return EntityOrientation.Left;
                    }
                }
            
                dist++;
            }
        }

        internal static IBridgeType GetTypeForBridge(BridgeType type)
        {
            switch (type)
            {
                case BridgeType.Rope:
                    return new RopeBridgeType();
                case BridgeType.Flat:
                    return new FlatBridgeType();
                case BridgeType.Arched:
                    return new ArchedBridgeType();
                default:
                    throw new ArgumentException("Unknown bridge type: " + type);
            }
        }

        public void SetVisible(bool state)
        {
            foreach (BridgePart part in bridgeParts)
            {
                part.gameObject.SetActive(state);
            }
        }

        public void AttachToMap()
        {
            if (_attached)
            {
                return;
            }

            foreach (BridgePart part in bridgeParts)
            {
                part.Tile.RegisterBridgePart(part, IsCave);
            }

            SetVisible(true);
            _attached = true;
        }

        public void DetachFromMap()
        {
            if (!_attached)
            {
                return;
            }

            DisableHighlighting();

            foreach (BridgePart part in bridgeParts)
            {
                if (part.Tile != null)
                {
                part.Tile.UnregisterBridgePart(part);
                }
            }

            SetVisible(false);
            _attached = false;
        }

        public void Destroy()
        {
            DisableHighlighting();

            foreach (BridgePart part in bridgeParts)
            {
                if (part.Tile != null)
                {
                part.Tile.UnregisterBridgePart(part);
                }

                UnityEngine.Object.Destroy(part.gameObject);
            }

            bridgeParts.Clear();
            segmentParts.Clear();
            _attached = false;
        }

        public void EnableHighlighting(OutlineType type)
        {
            foreach (BridgePart part in bridgeParts)
            {
                _outlineCoordinator.AddObject(part, type, 1);
            }
        }

        public void DisableHighlighting()
        {
            foreach (BridgePart part in bridgeParts)
            {
                _outlineCoordinator.RemoveObject(part, 1);
            }
        }

        public void SetPropertyBlock(MaterialPropertyBlock propertyBlock)
        {
            Color opacityColor = propertyBlock.GetColor(ShaderPropertyIds.BaseColor);
            foreach (BridgePart part in bridgeParts)
            {
                Renderer[] renderers = part.GetComponentsInChildren<Renderer>();
                foreach (Renderer renderer in renderers)
                {
                    // Merge instead of replacing - the block also carries the slope shear
                    // (_ShearY), and wholesale replacement wipes it (sloped deck renders as staircase).
                    renderer.GetPropertyBlock(_opacityMergeBlock);
                    _opacityMergeBlock.SetColor(ShaderPropertyIds.BaseColor, opacityColor);
                    renderer.SetPropertyBlock(_opacityMergeBlock);
                }
            }
        }

        /// <summary>
        /// Bridge is longitudinal if going south-north instead of west-east.
        /// </summary>
        public bool IsLongitudinal()
        {
            return verticalOrientation;
        }

        public ReadOnlyCollection<BridgePart> GetBridgeParts()
        {
            return bridgeParts.AsReadOnly();
        }

        public BridgePart GetBridgePart(int index)
        {
            return bridgeParts[index];
        }

        public int SegmentCount => segments.Length;
        public int SegmentPartCount => segmentParts.Count;

        public BridgePart GetSegmentPart(int index)
        {
            return segmentParts[index];
        }

        public BridgePart GetPart(int segmentIndex, int laneIndex)
        {
            foreach (BridgePart part in bridgeParts)
            {
                if (part.SegmentIndex == segmentIndex && part.LaneIndex == laneIndex)
                {
                    return part;
                }
            }

            return null;
        }

        public List<BridgePart> GetSegmentParts(int segmentIndex)
        {
            int startCoord = verticalOrientation ? Mathf.Min(firstY, secondY) : Mathf.Min(firstX, secondX);
            List<BridgePart> result = new List<BridgePart>();
            foreach (BridgePart part in bridgeParts)
            {
                int partCoord = verticalOrientation ? part.Tile.Y : part.Tile.X;
                if (partCoord - startCoord == segmentIndex)
                {
                    result.Add(part);
                }
            }

            return result;
        }

        public void HighlightSegment(int segmentIndex, OutlineType type)
        {
            foreach (BridgePart part in GetSegmentParts(segmentIndex))
            {
                _outlineCoordinator.AddObject(part, type, 1);
            }
        }

        public void HighlightPart(BridgePart part, OutlineType type)
        {
            _outlineCoordinator.AddObject(part, type, 1);
        }

        public void UnhighlightPart(BridgePart part)
        {
            _outlineCoordinator.RemoveObject(part, 1);
        }

        public string GetSegmentsString()
        {
            return BridgePartTypeUtils.EncodeSegments(segments);
        }

        public bool[] GetSupportPositions()
        {
            bool[] supports = new bool[segments.Length];
            for (int i = 0; i < segments.Length; i++)
            {
                supports[i] = segments[i] == BridgePartType.Support;
            }

            return supports;
        }

        public bool HasSurfaceAnchor(int x, int y)
        {
            return HasAnchor(x, y, false);
        }

        public bool HasCaveAnchor(int x, int y)
        {
            return HasAnchor(x, y, true);
        }

        private bool HasAnchor(int x, int y, bool cave)
        {
            int startX = Mathf.Min(firstX, secondX);
            int endX = Mathf.Max(firstX, secondX);
            int startY = Mathf.Min(firstY, secondY);
            int endY = Mathf.Max(firstY, secondY);

            bool LevelMatches(int level) => cave ? level < 0 : level >= 0;
            return (LevelMatches(firstLevel) && x == startX && y == startY)
                || (LevelMatches(secondLevel) && x == endX + 1 && y == endY + 1);
        }

        public void RefreshHeights(Map map)
        {
            if (!_attached)
            {
                return;
            }

            int startX = Mathf.Min(firstX, secondX);
            int endX = Mathf.Max(firstX, secondX);
            int startY = Mathf.Min(firstY, secondY);
            int endY = Mathf.Max(firstY, secondY);
            int bridgeLength = (verticalOrientation ? endY - startY : endX - startX) + 2;

            IBridgeType bridgeTypeCalc = GetTypeForBridge(bridgeType);
            int startHeight = GetAbsoluteHeight(map[startX, startY], firstLevel);
            int endHeight = GetAbsoluteHeight(map[endX + 1, endY + 1], secondLevel);
            float heightStep = (float)(endHeight - startHeight) / (bridgeLength - 1);

            foreach (BridgePart part in bridgeParts)
            {
                float totalHeight = CalculateHeightAtPoint(part.SegmentIndex, bridgeTypeCalc, bridgeLength,
                    startHeight, endHeight, heightStep);
                float totalHeightAfter = CalculateHeightAtPoint(part.SegmentIndex + 1, bridgeTypeCalc, bridgeLength,
                    startHeight, endHeight, heightStep);
                int delta = Mathf.RoundToInt(totalHeightAfter - totalHeight);
                part.UpdateHeight(totalHeight, delta);
            }
        }

        public BridgeShapeState CaptureShapeState()
        {
            return new BridgeShapeState(bridgeType, GetSegmentsString(), additionalData,
                _rememberedFlatSupports, _rememberedArchSteepness);
        }

        public bool TryPrepareShapeChange(BridgeType target, out BridgeShapeState state, out string error)
        {
            state = null;
            error = string.Empty;
            if ((bridgeType != BridgeType.Flat && bridgeType != BridgeType.Arched)
                || (target != BridgeType.Flat && target != BridgeType.Arched))
            {
                error = "Rope bridges cannot change shape.";
                return false;
            }
            if (!Data.IsTypeAllowed(target))
            {
                error = $"This material does not support {target.ToString().ToLowerInvariant()} bridges.";
                return false;
            }
            if (Width > Data.MaxWidth)
            {
                error = "This material does not support the bridge's width.";
                return false;
            }

            int length = (verticalOrientation ? Mathf.Abs(secondY - firstY) : Mathf.Abs(secondX - firstX)) + 1;
            if (length < BridgeDefaults.MinLength || length > BridgeDefaults.MaxLength || length != segments.Length)
            {
                error = $"Bridge length must be between {BridgeDefaults.MinLength} and {BridgeDefaults.MaxLength} tiles and match its layout.";
                return false;
            }
            if (target == BridgeType.Arched && length < 2)
            {
                error = "Arched bridges need at least 2 tiles.";
                return false;
            }

            bool[] flatSupports = bridgeType == BridgeType.Flat ? GetSupportPositions() : _rememberedFlatSupports;
            int? archSteepness = bridgeType == BridgeType.Arched ? additionalData : _rememberedArchSteepness;
            string newSegments;
            int extraArgument = 0;
            if (target == BridgeType.Flat && flatSupports != null)
            {
                if (flatSupports.Length != length
                    || !BridgeStructureUtils.ConstructFlatBridge(flatSupports, out BridgePartType?[] parts))
                {
                    error = "The remembered flat support layout is invalid.";
                    return false;
                }
                for (int i = 0; i < parts.Length; i++)
                {
                    BridgePartType part = parts[i].Value;
                    if (!Data.HasPart(part) && (part == BridgePartType.Bracing
                        || part == BridgePartType.DoubleBracing || part == BridgePartType.DoubleAbutment)
                        && Data.HasPart(BridgePartType.Crown))
                    {
                        parts[i] = BridgePartType.Crown;
                    }
                }
                newSegments = BridgePartTypeUtils.EncodeSegments(parts.Select(part => part.Value).ToArray());
            }
            else
            {
                newSegments = BridgeDefaults.GetDefaultSegments(target, Data, length);
            }
            if (target == BridgeType.Arched)
            {
                extraArgument = archSteepness ?? GetTypeForBridge(target).ExtraArguments[0];
                if (!GetTypeForBridge(target).ExtraArguments.Contains(extraArgument))
                {
                    error = "The remembered arch steepness is not supported.";
                    return false;
                }
            }

            foreach (BridgePartType part in BridgePartTypeUtils.DecodeSegments(newSegments))
            {
                if (!Data.HasPart(part))
                {
                    error = $"This material has no {part.ToHumanFriendlyName()} bridge segment.";
                    return false;
                }
            }
            state = new BridgeShapeState(target, newSegments, extraArgument, flatSupports, archSteepness);
            return true;
        }

        public void ApplyShapeState(Map map, BridgeShapeState state)
        {
            bridgeType = state.Type;
            _rememberedFlatSupports = state.CopyFlatSupports();
            _rememberedArchSteepness = state.RememberedArchSteepness;
            Rebuild(map, Data, state.Segments, state.AdditionalData);
        }

        public void Rebuild(Map map, BridgeData newData, string newSegments, int newAdditionalData)
        {
            DisableHighlighting();

            BridgePartType[] oldSegments = segments;
            BridgePavementData[,] pavements = CapturePavements(bridgeParts, oldSegments.Length);

            foreach (BridgePart part in bridgeParts)
            {
                if (part.Tile != null)
                {
                part.Tile.UnregisterBridgePart(part);
                }

                UnityEngine.Object.Destroy(part.gameObject);
            }

            bridgeParts.Clear();
            segmentParts.Clear();
            _attached = false;

            Data = newData;
            segments = BridgePartTypeUtils.DecodeSegments(newSegments);
            additionalData = newAdditionalData;

            if (segments.Length != oldSegments.Length)
            {
                pavements = null;
            }

            ConstructBridge(map, pavements);
            Rebuilt?.Invoke();
        }

        public void Serialize(XmlDocument document, XmlElement localRoot)
        {
            localRoot.SetAttribute("data", Data.Name);
            localRoot.SetAttribute("type", bridgeType.ToString().ToUpperInvariant());
            localRoot.SetAttribute("firstFloor", firstLevel.ToString());
            localRoot.SetAttribute("firstX", firstX.ToString());
            localRoot.SetAttribute("firstY", firstY.ToString());
            localRoot.SetAttribute("secondFloor", secondLevel.ToString());
            localRoot.SetAttribute("secondX", secondX.ToString());
            localRoot.SetAttribute("secondY", secondY.ToString());
            localRoot.SetAttribute("sag", additionalData.ToString());
            localRoot.SetAttribute("orientation", verticalOrientation ? "true" : "false");
            localRoot.SetAttribute("surfaced", surfaced ? "true" : "false");
            string paving = _pavementSerializer.Encode(bridgeParts);
            if (paving != null)
            {
                localRoot.SetAttribute("paving", paving);
            }
            localRoot.InnerText = BridgePartTypeUtils.EncodeSegments(segments);
        }
    }
}

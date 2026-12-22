using Warlander.Deedplanner.Domain;

namespace Warlander.Deedplanner.Bridges
{
    public readonly struct BridgePlacementRequest
    {
        public BridgeSpan Span { get; }
        public BridgeData Material { get; }
        public BridgeType Type { get; }
        public int AdditionalData { get; }
        public string Segments { get; }

        public BridgePlacementRequest(TileCoords start, TileCoords end, BridgeData material, BridgeType type,
            int additionalData, string segments)
            : this(new BridgeSpan(start, end), material, type, additionalData, segments)
        {
        }

        public BridgePlacementRequest(BridgeSpan span, BridgeData material, BridgeType type,
            int additionalData, string segments)
        {
            Span = span;
            Material = material;
            Type = type;
            AdditionalData = additionalData;
            Segments = segments;
        }
    }
}

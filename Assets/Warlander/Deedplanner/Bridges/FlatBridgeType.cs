namespace Warlander.Deedplanner.Bridges
{
    public class FlatBridgeType : IBridgeType
    {
        public string Name => "flat";
        public BridgeType Type => BridgeType.Flat;
        public int[] ExtraArguments { get; } = { 0 };
        
        public int CalculateAddedHeight(int currentSegment, int bridgeLength, float startHeight, float endHeight, int extraArgument)
        {
            return 0;
        }
    }
}

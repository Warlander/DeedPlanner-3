namespace Warlander.Deedplanner.Bridges
{
    public interface IBridgeType
    {
        string Name { get; }
        int[] ExtraArguments { get; }
        BridgeType Type { get; }
        int CalculateAddedHeight(int currentSegment, int bridgeLength, float startHeight, float endHeight, int extraArgument);
    }
}

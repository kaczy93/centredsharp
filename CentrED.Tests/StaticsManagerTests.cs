using CentrED.Map;

namespace CentrED.Tests;

public class StaticsManagerTests
{
    private const ushort WIDTH = 16;
    private const ushort HEIGHT = 8;

    [Theory]
    [InlineData(0, 0)]
    [InlineData(WIDTH - 1, HEIGHT - 1)]
    [InlineData(WIDTH, 0)]
    [InlineData(WIDTH, HEIGHT)]
    [InlineData(WIDTH - 1, HEIGHT)]
    [InlineData(-1, 0)]
    [InlineData(0, -1)]
    public void GetReturnsNothingOnEmptyOrOutsidePositions(int x, int y)
    {
        var statics = new StaticsManager();
        statics.Initialize(WIDTH, HEIGHT);

        Assert.Empty(statics.Get(x, y));
    }
}

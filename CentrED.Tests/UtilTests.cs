using CentrED.Utils;

namespace CentrED.Tests;

public class UtilTests
{
    [Fact]
    public void OrderByNameIgnoresCase()
    {
        string[] names = ["sand", "Grass", "dirt", "Water"];

        Assert.Equal(["dirt", "Grass", "sand", "Water"], names.OrderByName());
    }
}

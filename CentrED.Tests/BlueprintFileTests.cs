using CentrED.Blueprints;

namespace CentrED.Tests;

public class BlueprintFileTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("centred-blueprints").FullName;

    public void Dispose() => Directory.Delete(_dir, true);

    [Theory]
    [InlineData("empty.csv", "")]
    [InlineData("header.csv", "id,x,y,z,hue,flags\n")]
    [InlineData("letters.csv", "id,x,y,z,hue,flags\n1,0,0,0,0,0\nabc,0,0,0,0,0\n")]
    [InlineData("big.csv", "id,x,y,z,hue,flags\n1,99999,0,0,0,0\n")]
    [InlineData("empty.txt", "")]
    [InlineData("cut.txt", "6 version\n1 template id\n")]
    [InlineData("count.txt", "6 version\n1\n-1\n-5 num components\n")]
    [InlineData("few.txt", "6 version\n1\n-1\n1 num components\n5 0\n")]
    [InlineData("empty.uoa", "")]
    [InlineData("cut.uoa", "\u0001\0\u0001\u0004ab")]
    [InlineData("empty.xml", "")]
    [InlineData("cut.xml", "<TilesEntry><Entry Name=\"a\">")]
    [InlineData("none.xml", "<TilesEntry><Entry Name=\"a\"></Entry></TilesEntry>")]
    [InlineData("other.dat", "abc")]
    public void Blueprint_EmptyOrDamagedFileHasNoTilesAndDoesNotThrow(string name, string content)
    {
        var path = Path.Combine(_dir, name);
        File.WriteAllText(path, content);
        var entry = new BlueprintTreeEntry(path, false, []);
        Assert.Empty(entry.Tiles);
        Assert.All(entry.Children, c => Assert.Empty(c.Tiles));
        if (entry.Children.Count == 0)
            Assert.EndsWith("(INVALID)", entry.Name);
        entry.Load(); // a second time changes nothing
        Assert.DoesNotContain("(INVALID)(INVALID)", entry.Name);
    }

    [Fact]
    public void Blueprint_GoodFileIsStillRead()
    {
        var path = Path.Combine(_dir, "good.csv");
        File.WriteAllText(path, "id,x,y,z,hue,flags\n0x10,0,0,5,7,0\n17,1,0,0,0,0\n");
        var entry = new BlueprintTreeEntry(path, false, []);
        Assert.Equal([0x10u, 17u], entry.Tiles.Select(t => t.Id));
        Assert.Equal("good.csv", entry.Name);
    }

    [Fact]
    public void MultiNames_BadLinesAreSkipped()
    {
        File.WriteAllText(Path.Combine(_dir, MultiNamesReader.FILE_NAME), "# names\n0x1,Boat\nabc,Bad\n\n0x1,Ship\n2,Castle, big\n");
        var names = MultiNamesReader.Read(_dir);
        Assert.Equal(2, names.Count);
        Assert.Equal("Ship", names[1]);
        Assert.Equal("Castle, big", names[2]);
    }
}

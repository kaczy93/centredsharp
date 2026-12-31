using System.Numerics;
using CentrED.UI;
using Hexa.NET.ImGui;

namespace CentrED.Tests;

public class ThemesTest
{
    public static TheoryData<float, float, float> Accents => new()
    {
        { 1, 0, 0 }, { 0, 1, 0 }, { 0, 0, 1 }, { 1, 0.5f, 0.5f }, { 0, 0.8f, 1 },
        { 1, 0.8f, 0 }, { 1, 1, 0 }, { 0.7f, 0.7f, 0.7f }, { 0.8f, 0.8f, 1 }
    };

    private static double Luminance(Vector4 c)
    {
        static double Linear(double v) => v <= 0.04045 ? v / 12.92 : Math.Pow((v + 0.055) / 1.055, 2.4);
        return 0.2126 * Linear(c.X) + 0.7152 * Linear(c.Y) + 0.0722 * Linear(c.Z);
    }

    [Theory]
    [MemberData(nameof(Accents))]
    public void DarkBackgroundKeepsColor(float r, float g, float b)
    {
        var color = new Vector4(r, g, b, 1);

        Assert.Equal(color, Themes.Readable(color, false));
    }

    [Theory]
    [MemberData(nameof(Accents))]
    public void LightBackgroundMakesColorReadable(float r, float g, float b)
    {
        var result = Themes.Readable(new Vector4(r, g, b, 0.5f), true);
        var background = Luminance(new Vector4(0.94f, 0.94f, 0.94f, 1));

        Assert.True((background + 0.05) / (Luminance(result) + 0.05) >= 4.5);
        Assert.Equal(0.5f, result.W);
    }

    [Fact]
    public void LightBackgroundKeepsAlreadyDarkColor()
    {
        var blue = new Vector4(0, 0, 1, 1);

        Assert.Equal(blue, Themes.Readable(blue, true));
    }

    [Fact]
    public void BuiltInThemesAreListed()
    {
        Assert.Equal(["Dark", "Light", "Classic"], Themes.Names);
    }

    [Theory]
    [InlineData("Light", "Light")]
    [InlineData("classic", "Classic")]
    [InlineData("Blue", "Dark")]
    [InlineData("", "Dark")]
    public void UnknownNameFallsBackToDark(string name, string expected)
    {
        Assert.Equal(expected, Themes.Find(name));
    }

    [Fact]
    public void ApplySetsStyleAndShadesFromBackground()
    {
        var context = ImGui.CreateContext();
        try
        {
            ImGui.SetCurrentContext(context);
            var style = ImGui.GetStyle();
            var green = new Vector4(0, 1, 0, 1);

            Themes.Apply("Light");
            var text = Luminance(style.Colors[(int)ImGuiCol.TextDisabled]);
            var background = Luminance(style.Colors[(int)ImGuiCol.WindowBg]);
            Assert.True((background + 0.05) / (text + 0.05) >= 4.5);
            Assert.NotEqual(green, Themes.Readable(green));

            Themes.Apply("Classic");
            Assert.Equal("Classic", Themes.Current);
            Assert.Equal(new Vector4(0.6f, 0.6f, 0.6f, 1), style.Colors[(int)ImGuiCol.TextDisabled]);
            Assert.Equal(green, Themes.Readable(green));

            Themes.Apply("Missing");
            Assert.Equal("Dark", Themes.Current);
            Assert.Equal(new Vector4(0.5f, 0.5f, 0.5f, 1), style.Colors[(int)ImGuiCol.TextDisabled]);
        }
        finally
        {
            Themes.Apply("Dark");
            ImGui.DestroyContext(context);
        }
    }

    [Theory]
    [InlineData("English")]
    [InlineData("Czech")]
    [InlineData("Italian")]
    [InlineData("Polski")]
    [InlineData("Português")]
    public void LanguageHasThemeLabels(string language)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(dir.FullName, "CentrEDSharp.sln")))
            dir = dir.Parent!;
        var lines = File.ReadAllLines(Path.Combine(dir.FullName, "CentrED", "Data", "Languages", language + ".txt"));

        foreach (var key in new[] { LangEntry.OPTION_THEME, LangEntry.OPTION_THEME_DARK, LangEntry.OPTION_THEME_LIGHT, LangEntry.OPTION_THEME_CLASSIC })
        {
            Assert.Contains(lines, l => l.StartsWith(key + "=") && l.Length > key.ToString().Length + 1);
        }
    }
}

using System.Numerics;
using Hexa.NET.ImGui;

namespace CentrED.UI;

public static class Themes
{
    public const string DARK = "Dark";
    public const string LIGHT = "Light";
    public const string CLASSIC = "Classic";

    private const float MAX_LIGHT_LUMINANCE = 0.15f;

    public static readonly string[] Names = [DARK, LIGHT, CLASSIC];

    private static bool _lightBackground;

    public static string Current { get; private set; } = DARK;

    public static string Find(string name) =>
        Names.FirstOrDefault(n => n.Equals(name, StringComparison.OrdinalIgnoreCase)) ?? DARK;

    public static void Apply(string name)
    {
        Current = Find(name);
        switch (Current)
        {
            case LIGHT:
                ImGui.StyleColorsLight();
                break;
            case CLASSIC:
                ImGui.StyleColorsClassic();
                break;
            default:
                ImGui.StyleColorsDark();
                break;
        }

        var colors = ImGui.GetStyle().Colors;
        _lightBackground = Luminance(colors[(int)ImGuiCol.WindowBg]) > 0.5f;
        colors[(int)ImGuiCol.TextDisabled] = Readable(colors[(int)ImGuiCol.TextDisabled]);
    }

    public static Vector4 Readable(Vector4 color) => Readable(color, _lightBackground);

    public static Vector4 Readable(Vector4 color, bool lightBackground)
    {
        var luminance = Luminance(color);
        if (!lightBackground || luminance <= MAX_LIGHT_LUMINANCE)
            return color;

        var scale = MAX_LIGHT_LUMINANCE / luminance;
        return new Vector4
        (
            ToSrgb(ToLinear(color.X) * scale),
            ToSrgb(ToLinear(color.Y) * scale),
            ToSrgb(ToLinear(color.Z) * scale),
            color.W
        );
    }

    private static float Luminance(Vector4 color) =>
        0.2126f * ToLinear(color.X) + 0.7152f * ToLinear(color.Y) + 0.0722f * ToLinear(color.Z);

    private static float ToLinear(float v) => v <= 0.04045f ? v / 12.92f : MathF.Pow((v + 0.055f) / 1.055f, 2.4f);

    private static float ToSrgb(float v) => v <= 0.0031308f ? v * 12.92f : 1.055f * MathF.Pow(v, 1 / 2.4f) - 0.055f;
}

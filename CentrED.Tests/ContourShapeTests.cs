using CentrED.Tools;

namespace CentrED.Tests;

public class ContourShapeTests
{
    // Draws the border of the square [x0, x1] x [y0, y1] as one stroke, using only the corners:
    // the shape must fill the gaps between points itself
    private static void DrawSquare(ContourShape shape, int x0, int y0, int x1, int y1)
    {
        shape.BeginStroke(x0, y0);
        shape.AddPoint(x1, y0);
        shape.AddPoint(x1, y1);
        shape.AddPoint(x0, y1);
        shape.AddPoint(x0, y0);
        shape.EndStroke();
    }

    [Fact]
    public void ClosedSquare_FillsInteriorAndOutline()
    {
        var shape = new ContourShape();
        DrawSquare(shape, 10, 10, 15, 15);
        var region = shape.ComputeRegion();
        Assert.Equal(36, region.Count); // 6 x 6, outline included
        Assert.Contains((12, 12), region);
        Assert.DoesNotContain((16, 12), region);
    }

    [Fact]
    public void OpenLine_HasNoRegion()
    {
        var shape = new ContourShape();
        shape.BeginStroke(0, 0);
        shape.AddPoint(20, 5);
        shape.EndStroke();
        Assert.Equal(21, shape.Count); // Bresenham keeps the line connected
        Assert.Empty(shape.ComputeRegion());
    }

    [Fact]
    public void LoopEndingNearStart_IsClosedAutomatically()
    {
        var shape = new ContourShape();
        shape.BeginStroke(0, 0);
        shape.AddPoint(10, 0);
        shape.AddPoint(10, 10);
        shape.AddPoint(0, 10);
        shape.AddPoint(0, 2); // stops 2 tiles before the start
        shape.EndStroke();
        Assert.Contains((5, 5), shape.ComputeRegion());
    }

    [Fact]
    public void UndoStroke_RemovesOnlyTheLastStroke()
    {
        var shape = new ContourShape();
        DrawSquare(shape, 0, 0, 5, 5);
        var count = shape.Count;
        shape.BeginStroke(20, 20);
        shape.AddPoint(25, 20);
        shape.EndStroke();
        Assert.True(shape.Count > count);
        shape.UndoStroke();
        Assert.Equal(count, shape.Count);
        shape.Clear();
        Assert.True(shape.IsEmpty);
    }
}

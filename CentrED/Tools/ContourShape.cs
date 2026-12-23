namespace CentrED.Tools;

// A closed outline drawn with the mouse in one or more strokes, and the area it encloses.
// Strokes are kept 8-connected, a loop ending next to its start is closed, and the interior is
// what a 4-connected flood from outside cannot reach.
public class ContourShape
{
    private const int CloseSnapDistance = 2;

    private readonly List<List<(int X, int Y)>> _strokes = [];
    private List<(int X, int Y)>? _current;
    private readonly HashSet<(int X, int Y)> _cells = [];

    public IReadOnlySet<(int X, int Y)> Cells => _cells;
    public int Count => _cells.Count;
    public bool Drawing => _current != null;
    public bool IsEmpty => _cells.Count == 0;

    public void BeginStroke(int x, int y)
    {
        _current = [];
        _strokes.Add(_current);
        AddPoint(x, y);
    }

    public void AddPoint(int x, int y)
    {
        if (_current == null)
            return;
        if (_current.Count == 0)
        {
            AddCell(x, y);
            return;
        }
        // Bresenham: fast mouse moves skip tiles, the outline must stay 8-connected
        var (x0, y0) = _current[^1];
        int dx = Math.Abs(x - x0), dy = -Math.Abs(y - y0);
        int sx = x0 < x ? 1 : -1, sy = y0 < y ? 1 : -1;
        var err = dx + dy;
        while (x0 != x || y0 != y)
        {
            var e2 = 2 * err;
            if (e2 >= dy) { err += dy; x0 += sx; }
            if (e2 <= dx) { err += dx; y0 += sy; }
            AddCell(x0, y0);
        }
    }

    private void AddCell(int x, int y)
    {
        _current!.Add((x, y));
        _cells.Add((x, y));
    }

    public void EndStroke()
    {
        if (_current == null)
            return;
        var stroke = _current;
        // A loop whose end lands next to its start is meant to be closed
        if (stroke.Count > 4 * CloseSnapDistance)
        {
            var (fx, fy) = stroke[0];
            var (lx, ly) = stroke[^1];
            if (Math.Max(Math.Abs(fx - lx), Math.Abs(fy - ly)) <= CloseSnapDistance)
                AddPoint(fx, fy);
        }
        _current = null;
        if (stroke.Count == 0)
            _strokes.Remove(stroke);
    }

    public void UndoStroke()
    {
        if (_strokes.Count == 0)
            return;
        _strokes.RemoveAt(_strokes.Count - 1);
        _current = null;
        _cells.Clear();
        foreach (var stroke in _strokes)
        foreach (var p in stroke)
            _cells.Add(p);
    }

    public void Clear()
    {
        _strokes.Clear();
        _cells.Clear();
        _current = null;
    }

    // Enclosed cells plus the outline cells that touch them (dangling tails are left out).
    // Empty when the outline is not closed.
    public HashSet<(int X, int Y)> ComputeRegion()
    {
        var interior = ComputeInterior();
        var region = new HashSet<(int X, int Y)>(interior);
        if (interior.Count == 0)
            return region;
        foreach (var (x, y) in _cells)
        {
            var touches = false;
            for (var dx = -1; dx <= 1 && !touches; dx++)
            for (var dy = -1; dy <= 1 && !touches; dy++)
                touches = interior.Contains((x + dx, y + dy));
            if (touches)
                region.Add((x, y));
        }
        return region;
    }

    private HashSet<(int X, int Y)> ComputeInterior()
    {
        var result = new HashSet<(int X, int Y)>();
        if (_cells.Count < 4)
            return result;
        int minX = _cells.Min(p => p.X) - 1, maxX = _cells.Max(p => p.X) + 1;
        int minY = _cells.Min(p => p.Y) - 1, maxY = _cells.Max(p => p.Y) + 1;
        int w = maxX - minX + 1, h = maxY - minY + 1;
        var blocked = new bool[w, h];
        foreach (var (x, y) in _cells)
            blocked[x - minX, y - minY] = true;
        var queue = new Queue<(int, int)>();
        blocked[0, 0] = true; // the expanded border never touches the outline
        queue.Enqueue((0, 0));
        while (queue.Count > 0)
        {
            var (cx, cy) = queue.Dequeue();
            Visit(cx + 1, cy);
            Visit(cx - 1, cy);
            Visit(cx, cy + 1);
            Visit(cx, cy - 1);
        }
        for (var x = 0; x < w; x++)
        for (var y = 0; y < h; y++)
            if (!blocked[x, y])
                result.Add((x + minX, y + minY));
        return result;

        void Visit(int nx, int ny)
        {
            if (nx < 0 || ny < 0 || nx >= w || ny >= h || blocked[nx, ny])
                return;
            blocked[nx, ny] = true;
            queue.Enqueue((nx, ny));
        }
    }
}

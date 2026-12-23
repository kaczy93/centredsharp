using CentrED.IO;
using CentrED.IO.Models;
using CentrED.Map;
using CentrED.UI;
using CentrED.UI.Windows;
using Hexa.NET.ImGui;
using Microsoft.Xna.Framework.Input;
using static CentrED.CentrED;
using static CentrED.LangEntry;

namespace CentrED.Tools;

public class LandBrushTool : BaseTool
{
    public override string Name => App.Lang.Get(LAND_BRUSH_WINDOW);
    public override Keys Shortcut => Keys.F7;

    private bool _fixedZ = false;
    private int _fixedHeightZ = 0, _randomZ = 0;
    private bool _fixEdges = false;
    private bool _fixInside = false;
    private LandBrushManagerWindow _managerWindow => UIManager.GetWindow<LandBrushManagerWindow>();

    internal override void Draw()
    {
        base.Draw();
        if (!App.Client.Running)
        {
            ImGui.Text(App.Lang.Get(NOT_CONNECTED));
            return;
        }
        _managerWindow.LandBrushCombo(ref App.LandBrush.ActiveName);
        ImGui.Checkbox(App.Lang.Get(LAND_BRUSH_FIX_EDGES), ref _fixEdges);
        ImGui.SetItemTooltip(App.Lang.Get(LAND_BRUSH_FIX_EDGES_TOOLTIP));
        if (_fixEdges)
        {
            ImGui.Checkbox(App.Lang.Get(LAND_BRUSH_FIX_INSIDE), ref _fixInside);
            ImGui.SetItemTooltip(App.Lang.Get(LAND_BRUSH_FIX_INSIDE_TOOLTIP));
        }
        else
        {
            ImGui.Checkbox(App.Lang.Get(FIXED_Z), ref _fixedZ);
            if (_fixedZ)
            {
                ImGui.SameLine();
                ImGuiEx.DragInt("##FixedHeightZ", ref _fixedHeightZ, 1, ZRange.MIN, ZRange.MAX);
            }
            ImGuiEx.DragInt(App.Lang.Get(ADD_RANDOM_Z), ref _randomZ, 1, 0, 127);
        }
    }

    private short CalculateNewZ(short height)
    {
        int result = height;
        if (_fixedZ)
        {
            result = _fixedHeightZ;
        }

        if (_randomZ > 0)
        {
            result += Random.Shared.Next(0, _randomZ);
        }

        return ZRange.Clamp(result);
    }

    // When a static covers the land, the tool gets the static: paint the land beneath it,
    // otherwise visible statics leave holes in the painted terrain.
    private LandObject? ToLand(TileObject? o)
    {
        if (o is LandObject lo)
            return lo;
        if (o is not StaticObject || !Client.IsValidX(o.Tile.X) || !Client.IsValidY(o.Tile.Y))
            return null;
        var land = MapManager.LandTiles[o.Tile.X, o.Tile.Y];
        return land != null && MapManager.CanDrawLand(land) ? land : null;
    }

    protected override void GhostApply(TileObject? o)
    {
        if (ToLand(o) is not { } lo)
            return;

        if (_fixEdges)
        {
            RepairTile(lo.Tile.X, lo.Tile.Y);
            return;
        }

        var defaultTransitionDirection = Direction.Up;
        {
            var direction = AddTransistion(lo, defaultTransitionDirection);
            var offsets = CalculateOffsets(direction);
            foreach (var valueTuple in offsets)
            {
                var newX = lo.Tile.X + valueTuple.Key.Item1;
                var newY = lo.Tile.Y + valueTuple.Key.Item2;
                if (Client.IsValidX(newX) && Client.IsValidY(newY))
                {
                    var tile = MapManager.LandTiles[newX, newY];
                    if (tile != null && MapManager.CanDrawLand(tile))
                    {
                        AddTransistion(tile, valueTuple.Value);
                    }
                }
            }
        }
    }

    private Dictionary<(int, int), Direction> CalculateOffsets(Direction dir)
    {
        var result = new Dictionary<(int, int), Direction>();
        if (dir == Direction.None)
        {
            return result;
        }
        foreach (var value in Enum.GetValues<Direction>())
        {
            if (value == Direction.None || value == Direction.All)
                continue;
            if (!dir.HasFlag(value))
                continue;

            var opposite = value.Opposite();

            if ((value & DirectionHelper.SideMask) > Direction.None)
            {
                //TODO: Sides are not working well yet
                // var offset = value.Offset();
                // result.TryGetValue(offset, out var d);
                // result[offset] = d | opposite;
            }
            else
            {
                var offset = value.Offset();
                result.TryGetValue(offset, out var d);
                result[offset] = d | value.Opposite();

                var offset2 = value.Prev().Offset();
                result.TryGetValue(offset2, out var d2);
                result[offset2] = d2 | value.Next().Next();

                var offset3 = value.Next().Offset();
                result.TryGetValue(offset3, out var d3);
                result[offset3] = d3 | value.Prev().Prev();
            }
        }
        return result;
    }

    private Direction AddTransistion(LandObject lo, Direction direction)
    {
        Direction result = Direction.None;
        if(App.LandBrush.Active == null)
            return result;

        var currentTileId = lo.Tile.Id;
        if (MapManager.GhostLandTiles.TryGetValue(lo, out var ghost))
        {
            currentTileId = ghost.Tile.Id;
        }
        var newTileId = currentTileId;
        LandBrushTransition? targetTransition = null;

        if (App.LandBrush.TileToLandBrushNames.TryGetValue(currentTileId, out var tileLandBrushNames))
        {
            //Current tile is defined in at least one brush
            if (!TryGetBestMatchingLandBrush(tileLandBrushNames, currentTileId, direction, out var fromBrushName, out var toBrushName))
            {
                if (App.MapManager.DebugLogging)
                {
                    Console.WriteLine($"More than one matching brush for {currentTileId},{direction}: {string.Join(',', tileLandBrushNames)}");
                }
            }
            
            var currentTileBrushName = fromBrushName;
            var currentTileBrush =  App.LandBrush.Brushes[currentTileBrushName];
            var targetDirection = direction;
            
            if (fromBrushName == toBrushName)
            {
                //Current tile is full tile
                if (currentTileBrush.TryGetMinimalTransition(App.LandBrush.ActiveName, direction, out targetTransition))
                {
                    result = targetTransition.Direction;
                }
            }
            else 
            {
                //Current tile is transition tile
                LandBrushTransition currentTransition = currentTileBrush.To[toBrushName].First(lbt => lbt.TileID == currentTileId);
                if (App.LandBrush.ActiveName == toBrushName)
                {
                    //Our active brush is to-brush, we will try adding direction to current transition
                    if (currentTransition.Contains(direction))
                    {
                        //Current transition has direction that we want, nothing to do
                        targetDirection = currentTransition.Direction;
                    }
                    else
                    {
                        //We have to look for transition tile that will merge current transition and our direciton
                        targetDirection = currentTransition.Direction | direction;
                    }
                }
                else if (App.LandBrush.ActiveName == fromBrushName)
                {
                    //Our active brush is from-brush, we will try subtracting direction from current transition
                    currentTileBrushName = toBrushName;
                    currentTileBrush =  App.LandBrush.Brushes[currentTileBrushName];
                    if ((~currentTransition.Direction).Contains(direction))
                    {
                        //Current transition has direction that we want, nothing to do
                        targetDirection = ~currentTransition.Direction;
                    }
                    else
                    {
                        //We have to look for transition tile in the opposite direction with inversions
                        targetDirection = ~(currentTransition.Direction & ~direction);
                    }
                }
                //Lets try to find transition from current tile brush to our active brush
                if (currentTileBrush.TryGetMinimalTransition(App.LandBrush.ActiveName, targetDirection, out targetTransition))
                {
                    result = targetTransition.Direction;
                }
                if (targetTransition == null)
                {
                    //We didn't find a proper transition, we will look for reversed transition
                    //Let's look only for either corners or sides to simplify the search
                    var mask = (direction & DirectionHelper.CornersMask) > Direction.None ?
                        DirectionHelper.CornersMask :
                        DirectionHelper.SideMask;
                    //We have to reverse the direction, because we are looking other way around
                    var reversedTransition = targetDirection.Reverse() & mask;

                    if (reversedTransition != Direction.None)
                    {
                        if (App.LandBrush.Active.TryGetMinimalTransition(currentTileBrushName, reversedTransition, out targetTransition))
                        {
                            // We have inverse the transition direction to get real result
                            result = ~targetTransition.Direction;
                        }
                    }
                }
            }
        }
        if (targetTransition != null)
        {
            //Found a proper transition tile
            newTileId = targetTransition.TileID;
        }
        else
        {
            if (App.LandBrush.Active.Tiles.Count > 0)
            {
                //fallback to full tile of active brush
                newTileId = App.LandBrush.Active.Tiles[Random.Shared.Next(App.LandBrush.Active.Tiles.Count)];
                result = Direction.All;
            }
            else
            {
                //No tiles in active brush, do nothing
                newTileId = currentTileId;
                result = Direction.None;
            }
        }
        if (newTileId != currentTileId)
        {
            //We have new id so apply the change
            lo.Visible = false;
            if (MapManager.GhostLandTiles.TryGetValue(lo, out var ghostTile))
            {
                ghostTile.LandTile.Id = newTileId; // Very dirty way to update in area mode
                ghostTile.UpdateId(newTileId);
            }
            else
            {
                var newTile = new LandTile(newTileId, lo.Tile.X, lo.Tile.Y, CalculateNewZ(lo.Tile.Z));
                MapManager.GhostLandTiles[lo] = new LandObject(newTile);
            }
        }
        if (!result.Contains(direction))
        {
            //If we got here, `result` should always be at least initial direction
            Console.WriteLine($"[Error][LandBrush] result doesn't contain direction {lo}, {direction}: {result}");;
            result |= direction;
        }
        return result;
    }

    private bool 
        TryGetBestMatchingLandBrush
    (
        List<(string, string)> tileLandBrushNames,
        uint tileId,
        Direction targetDirection,
        out string fromBrushName,
        out string toBrushName
    )
    {
        //This whole function is a total mess, can we simplify it?
        bool result = true;
        (string, string) resultNames;

        //Lets count directions in each brush
        var minDirectionCount = int.MaxValue;
        var brushesWithDirection = new List<(string, string, Direction, int)>();
        foreach (var (from, to) in tileLandBrushNames)
        {
            var brush =  App.LandBrush.Brushes[from];
            Direction direction;
            if (from == to)
            {
                //Full tile
                direction = Direction.All;
            }
            else
            {
                direction = brush.To[to].First(lbt => lbt.TileID == tileId).Direction;
            }
            var directionCount = direction.Count();
            if(directionCount < minDirectionCount)
            {
                minDirectionCount = directionCount;
            }
            brushesWithDirection.Add((from, to, direction, directionCount));
        }

        var minimalBrushes = brushesWithDirection
                     .Where(x => x.Item4 == minDirectionCount)
                     .ToList();
        
        if (minimalBrushes.Count > 1)
        {
            // Get the brush that has transition in the target direction
            if (minimalBrushes.Exists(x => x.Item3.Contains(targetDirection)))
            {
                var bestMatch = minimalBrushes.First(x => x.Item3.Contains(targetDirection));
                resultNames = (bestMatch.Item1, bestMatch.Item2);
            }
            else
            {
                var bestMatch = minimalBrushes.First();
                resultNames = (bestMatch.Item1, bestMatch.Item2);
                result = false;
            }
        }
        else
        {
            resultNames = (minimalBrushes[0].Item1, minimalBrushes[0].Item2);
        }
        fromBrushName = resultNames.Item1;
        toBrushName = resultNames.Item2;

        return result;
    }

    #region Fix edges (repair mode)

    // A tile's art is determined by which brush owns each of its four diamond corners
    // (Up=NW, Right=NE, Down=SE, Left=SW); each corner is shared with three neighbours.

    private static readonly Direction[] LatticeCorners = { Direction.Up, Direction.Right, Direction.Down, Direction.Left };
    private static readonly Direction CornerMask = Direction.Up | Direction.Right | Direction.Down | Direction.Left;

    private static Direction Complement(Direction d) => (Direction)(byte)~(byte)d;

    private static Direction CornerFromOffset(int dx, int dy) => (dx, dy) switch
    {
        (-1, -1) => Direction.Up,
        (1, -1) => Direction.Right,
        (1, 1) => Direction.Down,
        (-1, 1) => Direction.Left,
        _ => Direction.None,
    };

    private uint EffectiveId(int x, int y)
    {
        if (!Client.IsValidX(x) || !Client.IsValidY(y))
            return 0;
        var lo = MapManager.LandTiles[x, y];
        if (lo == null)
            return 0;
        if (MapManager.GhostLandTiles.TryGetValue(lo, out var ghost))
            return ghost.Tile.Id;
        return lo.Tile.Id;
    }

    // Full tiles give from==to; ambiguous ids prefer a pair involving the active brush.
    private bool TryGetPair(uint tileId, out string from, out string to, out Direction dir)
    {
        from = to = "";
        dir = Direction.None;
        if (!App.LandBrush.TileToLandBrushNames.TryGetValue(tileId, out var pairs) || pairs.Count == 0)
            return false;
        var best = pairs[0];
        foreach (var p in pairs)
        {
            if (p.Item1 == App.LandBrush.ActiveName || p.Item2 == App.LandBrush.ActiveName)
            {
                best = p;
                break;
            }
        }
        from = best.Item1;
        to = best.Item2;
        if (from != to)
        {
            var lb = App.LandBrush.Brushes;
            if (lb.TryGetValue(from, out var fb) && fb.To.TryGetValue(to, out var lst))
            {
                var tr = lst.FirstOrDefault(t => t.TileID == tileId);
                if (tr != null)
                    dir = tr.Direction;
            }
        }
        return true;
    }

    private string? TileCornerBrush(int x, int y, Direction corner)
    {
        var id = EffectiveId(x, y);
        if (id == 0 || !TryGetPair(id, out var from, out var to, out var dir))
            return null;
        if (from == to)
            return from;
        return (dir & corner) != Direction.None ? to : from;
    }

    // Majority vote of the four tiles sharing the point, tie-broken toward the active brush.
    private string? LatticeBrush(int x, int y, Direction corner)
    {
        var (dx, dy) = corner.Offset();
        Span<(int tx, int ty, Direction c)> shares = stackalloc (int, int, Direction)[4]
        {
            (x, y, corner),
            (x + dx, y, CornerFromOffset(-dx, dy)),
            (x, y + dy, CornerFromOffset(dx, -dy)),
            (x + dx, y + dy, CornerFromOffset(-dx, -dy)),
        };
        var votes = new Dictionary<string, int>();
        foreach (var (tx, ty, c) in shares)
        {
            var b = TileCornerBrush(tx, ty, c);
            if (b == null)
                continue;
            votes.TryGetValue(b, out var n);
            votes[b] = n + 1;
        }
        if (votes.Count == 0)
            return null;
        var max = votes.Values.Max();
        if (votes.TryGetValue(App.LandBrush.ActiveName, out var av) && av == max)
            return App.LandBrush.ActiveName;
        return votes.First(kv => kv.Value == max).Key;
    }

    // Corner order Up,Right,Down,Left.
    private List<uint> ValidTiles(string?[] cornerBrushes)
    {
        var result = new List<uint>();
        if (cornerBrushes.Any(b => b == null))
            return result;
        var distinct = cornerBrushes.Distinct().ToList();
        var lb = App.LandBrush.Brushes;
        if (distinct.Count == 1)
        {
            if (lb.TryGetValue(distinct[0]!, out var b))
                result.AddRange(b.Tiles);
            return result;
        }
        if (distinct.Count > 2)
            return result; // no art for three-brush junctions
        string a = distinct[0]!, other = distinct[1]!;
        Direction otherBits = Direction.None;
        for (var i = 0; i < 4; i++)
        {
            if (cornerBrushes[i] == other)
                otherBits |= LatticeCorners[i];
        }
        if (lb.TryGetValue(a, out var ab) && ab.To.TryGetValue(other, out var fwd))
            foreach (var t in fwd)
                if ((t.Direction & CornerMask) == otherBits)
                    result.Add(t.TileID);
        if (lb.TryGetValue(other, out var ob) && ob.To.TryGetValue(a, out var rev))
            foreach (var t in rev)
                if ((Complement(t.Direction) & CornerMask) == otherBits)
                    result.Add(t.TileID);
        return result;
    }

    private void SetGhost(LandObject lo, uint newId)
    {
        lo.Visible = false;
        if (MapManager.GhostLandTiles.TryGetValue(lo, out var ghost))
        {
            ghost.LandTile.Id = newId;
            ghost.UpdateId(newId);
        }
        else
        {
            MapManager.GhostLandTiles[lo] = new LandObject(new LandTile(newId, lo.Tile.X, lo.Tile.Y, lo.Tile.Z));
        }
    }

    private void RepairTile(int x, int y)
    {
        if (!Client.IsValidX(x) || !Client.IsValidY(y))
            return;
        var lo = MapManager.LandTiles[x, y];
        if (lo == null || !MapManager.CanDrawLand(lo))
            return;
        if (!App.LandBrush.Brushes.TryGetValue(App.LandBrush.ActiveName, out var active))
            return;

        var corners = new string?[4];
        for (var i = 0; i < 4; i++)
            corners[i] = LatticeBrush(x, y, LatticeCorners[i]);
        if (corners.Any(c => c == null))
            return;

        var distinct = corners.Distinct().ToList();
        if (distinct.Count == 1)
        {
            if (distinct[0] != App.LandBrush.ActiveName || !_fixInside)
                return;
            if (MapManager.GhostLandTiles.ContainsKey(lo))
                return; // one re-roll per drag, not per mouse move
            if (active.Tiles.Count == 0)
                return;
            SetGhost(lo, active.Tiles[Random.Shared.Next(active.Tiles.Count)]);
            return;
        }

        if (!distinct.Contains(App.LandBrush.ActiveName))
            return;
        var valid = ValidTiles(corners);
        if (valid.Count == 0)
            return;
        var currentId = EffectiveId(x, y);
        if (valid.Contains(currentId))
            return;
        SetGhost(lo, valid[Random.Shared.Next(valid.Count)]);
    }

    #endregion

    protected override void GhostClear(TileObject? o)
    {
        if (ToLand(o) is { } lo)
        {
            for (int x = -1; x <= 1; x++)
            {
                for (int y = -1; y <= 1; y++)
                {
                    var newX = lo.Tile.X + x;
                    var newY = lo.Tile.Y + y;
                    if (Client.IsValidX(newX) && Client.IsValidY(newY))
                    {
                        var tile = MapManager.LandTiles[newX, newY];
                        if (tile != null)
                        {
                            tile.Reset();
                            MapManager.GhostLandTiles.Remove(tile);
                        }
                    }
                }
            }
        }
    }

    protected override void InternalApply(TileObject? o)
    {
        if (ToLand(o) is { } lo)
        {
            for (int x = -1; x <= 1; x++)
            {
                for (int y = -1; y <= 1; y++)
                {
                    var newX = lo.Tile.X + x;
                    var newY = lo.Tile.Y + y;
                    if (Client.IsValidX(newX) && Client.IsValidY(newY))
                    {
                        var tile = MapManager.LandTiles[newX, newY];
                        if (tile != null && MapManager.GhostLandTiles.TryGetValue(tile, out var ghostTile))
                        {
                            tile.LandTile.ReplaceLand(ghostTile.Tile.Id, ghostTile.Tile.Z);
                        }
                    }
                }
            }
        }
    }

    public override void GrabZ(short z)
    {
        _fixedZ = true;
        _fixedHeightZ = z;
    }
}
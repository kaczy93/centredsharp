using CentrED.Map;
using CentrED.UI;
using CentrED.UI.Windows;
using CentrED.Utils;
using Hexa.NET.ImGui;
using Microsoft.Xna.Framework.Input;
using static CentrED.CentrED;
using static CentrED.LangEntry;

namespace CentrED.Tools;

public class DrawTool : BaseTool
{
    private readonly TilesWindow _tilesWindow;
    private readonly BlueprintsWindow _blueprintsWindow;
    private HueTool _hueTool;
    public DrawTool()
    {
        _tilesWindow = UIManager.GetWindow<TilesWindow>();
        _blueprintsWindow = UIManager.GetWindow<BlueprintsWindow>();
    }

    public override void PostConstruct(MapManager mapManager)
    {
        _hueTool = mapManager.Tools.OfType<HueTool>().First();
    }

    public override string Name => App.Lang.Get(DRAW_TOOL);
    public override Keys Shortcut => Keys.F2;

    enum DrawSource
    {
        TILE,
        TILE_SET,
        BLUEPRINT
    }

    enum DrawMode
    {
        ON_TOP,
        REPLACE,
        COPY_Z,
        FIXED_Z
    }

    private int _drawSource;
    private int _drawMode;
    private int _randomZ;
    private bool _withHue;
    private bool _emptyTileOnly;
    private bool _showVirtualLayer;
    private bool _tileSetSequential;
    private bool _snapToTerrain;

    private List<uint> _tileSetValues => _tilesWindow.ActiveTileSetValues;

    internal override void Draw()
    {
        ImGui.Text(App.Lang.Get(SOURCE));
        ImGui.RadioButton(App.Lang.Get(TILES), ref _drawSource, (int)DrawSource.TILE);
        ImGui.RadioButton(App.Lang.Get(TILE_SET), ref _drawSource, (int)DrawSource.TILE_SET);
        if (_tileSetValues.Count <= 0)
        {
            ImGui.SameLine();
            ImGui.TextDisabled(App.Lang.Get(EMPTY));
        }
        ImGui.RadioButton(App.Lang.Get(BLUEPRINTS), ref _drawSource, (int)DrawSource.BLUEPRINT);
        
        ImGui.Separator();
        ImGui.Text(App.Lang.Get(SOURCE_PARAMETERS));
        if (_drawSource == (int)DrawSource.TILE_SET)
        {
            
            ImGuiEx.TwoWaySwitch(App.Lang.Get(RANDOM), App.Lang.Get(SEQUENTIAL), ref _tileSetSequential);
        }
        if (_drawSource == (int)DrawSource.BLUEPRINT)
        {
            ImGui.BeginDisabled(_drawMode != (int)DrawMode.ON_TOP);
            ImGui.Checkbox(App.Lang.Get(SNAP_TO_TERRAIN), ref _snapToTerrain);
            ImGui.EndDisabled();
        }

        ImGui.Separator();
        ImGui.Text(App.Lang.Get(MODE));
        var modeChanged = ImGui.RadioButton(App.Lang.Get(ON_TOP), ref _drawMode, (int)DrawMode.ON_TOP);
        ImGui.SetItemTooltip(App.Lang.Get(ON_TOP_TOOLTIP));
        modeChanged |= ImGui.RadioButton(App.Lang.Get(REPLACE), ref _drawMode, (int)DrawMode.REPLACE);
        ImGui.SetItemTooltip(App.Lang.Get(REPLACE_TOOLTIP));
        modeChanged |= ImGui.RadioButton(App.Lang.Get(COPY_Z), ref _drawMode, (int)DrawMode.COPY_Z);
        ImGui.SetItemTooltip(App.Lang.Get(COPY_Z_TOOLTIP));
        modeChanged |= ImGui.RadioButton(App.Lang.Get(FIXED_Z), ref _drawMode, (int)DrawMode.FIXED_Z);
        ImGui.SetItemTooltip(App.Lang.Get(FIXED_Z_TOOLTIP));

        if (modeChanged)
        {
            MapManager.UseVirtualLayer = _drawMode == (int)DrawMode.FIXED_Z;
            MapManager.ShowVirtualLayer = MapManager.UseVirtualLayer && _showVirtualLayer;
        }

        if (_drawMode == (int)DrawMode.FIXED_Z)
        {
            ImGui.Separator();

            ImGui.Text(App.Lang.Get(MODE_PARAMETERS));
            ImGuiEx.DragInt(App.Lang.Get(FIXED_Z), ref MapManager.VirtualLayerZ, 1, ZRange.MIN, ZRange.MAX);
            if (ImGui.Checkbox(App.Lang.Get(SHOW_VIRTUAL_LAYER), ref _showVirtualLayer))
            {
                MapManager.ShowVirtualLayer = _showVirtualLayer;
            }
        }

        ImGui.Separator();
        ImGui.Text(App.Lang.Get(COMMON_PARAMETERS));
        DrawChance();
        ImGui.Checkbox(App.Lang.Get(WITH_HUE), ref _withHue);
        ImGui.SetItemTooltip(App.Lang.Get(WITH_HUE_TOOLTIP));

        ImGuiEx.DragInt(App.Lang.Get(ADD_RANDOM_Z), ref _randomZ, 1, 0, 127);
        ImGui.SetItemTooltip(App.Lang.Get(ADD_RANDOM_Z_TOOLTIP));

        ImGui.Checkbox(App.Lang.Get(EMPTY_TILE_ONLY), ref _emptyTileOnly);
        ImGui.SetItemTooltip(App.Lang.Get(EMPTY_TILE_ONLY_TOOLTIP));
    }

    public override void OnActivated(TileObject? o)
    {
        if (_drawMode == (int)DrawMode.FIXED_Z)
        {
            MapManager.UseVirtualLayer = true;
            MapManager.ShowVirtualLayer = _showVirtualLayer;
        }
    }

    public override void OnDeactivated(TileObject? o)
    {
        base.OnDeactivated(o);
        MapManager.UseVirtualLayer = false;
        MapManager.ShowVirtualLayer = false;
    }

    protected override void GhostApply(TileObject? o)
    {
        o = TransformTarget(o);
        if (o == null)
            return;

        // the virtual layer can resolve to a filtered tile
        if (!MapManager.CanEdit(o))
            return;

        if (!CanDrawOn(o))
            return;

        if (_drawSource == (int)DrawSource.TILE_SET && _tilesWindow.ActiveTileSetValues.Count == 0)
        {
            return;
        }
        
        uint ghostId = (DrawSource)_drawSource switch
        {
            DrawSource.TILE => _tilesWindow.SelectedIds.GetRandom() ?? 0,
            DrawSource.TILE_SET when _tileSetSequential => GetSequentialTileId(o.Tile.X, o.Tile.Y),
            DrawSource.TILE_SET => _tileSetValues.GetRandom() ?? 0,
            DrawSource.BLUEPRINT => 0,
            _ => throw new ArgumentException($"Invalid draw source {_drawSource}")
        };

        if (_drawMode == (int)DrawMode.REPLACE && o is StaticObject so)
        {
            so.Highlighted = true;
        }
        
        if (_drawSource == (int)DrawSource.BLUEPRINT)
        {
            var tiles = _blueprintsWindow.Active;
            if (tiles.Count <= 0)
                return;

            var ghosts = new List<StaticObject>();
            foreach (var t in tiles)
            {
                // the server closes the connection on objects outside the map or with an unknown id
                if (!Client.IsValidX(o.Tile.X + t.X) || !Client.IsValidY(o.Tile.Y + t.Y) ||
                    t.Id >= MapManager.UoFileManager.TileData.StaticData.Length)
                    continue;

                short newZ = ZRange.Clamp(CalculateNewZ(o) + t.Z);
                if (_snapToTerrain && _drawMode == (int)DrawMode.ON_TOP)
                {
                    var tile = MapManager.GetLandTile(o.Tile.X + t.X, o.Tile.Y + t.Y);
                    if (tile != null)
                        newZ = ZRange.Clamp(tile.Z + t.Z);
                }
                
                var newTile = new StaticTile
                (
                    t.Id,
                    (ushort)(o.Tile.X + t.X),
                    (ushort)(o.Tile.Y + t.Y),
                    newZ,
                    _withHue ? _hueTool.ActiveHue : t.Hue
                );
                ghosts.Add(new StaticObject(newTile));
            }
            if (ghosts.Count > 0)
                MapManager.StaticsManager.AddGhosts(o, ghosts);
        }
        else if (_tilesWindow.ObjectMode)
        {
            //TODO: Should we pool ghost tiles to avoid allocation?
            var newTile = new StaticTile
            (
                ghostId,
                o.Tile.X,
                o.Tile.Y,
                CalculateNewZ(o),
                _withHue ? _hueTool.ActiveHue : (ushort)0
            );
            MapManager.StaticsManager.AddGhost(o, new StaticObject(newTile));
        }
        else if (o is LandObject lo)
        {
            o.Visible = false;
            var newTile = new LandTile(ghostId, o.Tile.X, o.Tile.Y, CalculateNewZ(o));
            MapManager.GhostLandTiles[lo] = new LandObject(newTile);
        }
    }

    protected override void GhostClear(TileObject? o)
    {
        o = TransformTarget(o);
        if (o == null)
            return;

        o.Reset();
        MapManager.StaticsManager.ClearGhost(o);
        if (o is LandObject lo)
        {
            MapManager.GhostLandTiles.Remove(lo);
        }
    }

    protected override void InternalApply(TileObject? o)
    {
        o = TransformTarget(o);
        if (o == null)
            return;

        if (!MapManager.CanEdit(o))
            return;

        if (_drawMode == (int)DrawMode.REPLACE && o is StaticObject so)
        {
            Client.Remove(so.StaticTile);
        }
        
        if (_drawSource == (int)DrawSource.BLUEPRINT)
        {
            foreach (var ghost in MapManager.StaticsManager.GetGhosts(o))
            {
                Client.Add(ghost.StaticTile);
            }
        }
        else if (_tilesWindow.ObjectMode)
        {
            if (MapManager.StaticsManager.TryGetGhost(o, out var ghostTile))
            {
                Client.Add(ghostTile.StaticTile);
            }
        }
        else if (o is LandObject lo)
        {
            if (MapManager.GhostLandTiles.TryGetValue(lo, out var ghostTile))
            {
                lo.LandTile.ReplaceLand(ghostTile.Tile.Id, ghostTile.Tile.Z);
            }
        }
    }

    public override void GrabZ(short z)
    {
        _drawMode = (int)DrawMode.FIXED_Z;
        MapManager.VirtualLayerZ = z;
    }

    private TileObject? TransformTarget(TileObject? o)
    {
        if (o == null)
            return o;
        
        if (App.MapManager.UseVirtualLayer && _tilesWindow.TerrainMode && o is VirtualLayerTile)
        {
            return App.MapManager.LandTiles[o.Tile.X, o.Tile.Y];
        }
        if (AreaMode && _tilesWindow.TerrainMode)
        {
            return App.MapManager.LandTiles[o.Tile.X, o.Tile.Y];
        }
        return o;
    }

    private short CalculateNewZ(TileObject o)
    {
        int height = o.Tile.Z;
        if (_drawMode == (int)DrawMode.FIXED_Z)
        {
            height = MapManager.VirtualLayerZ;
        }
        else if (_drawMode == (int)DrawMode.ON_TOP && o is StaticObject)
        {
            height += MapManager.GetStaticData(o.Tile.Id).Height;
        }

        if (_randomZ > 0)
        {
            //Should it be +/-?
            height += Random.Shared.Next(0, _randomZ);
        }
        return ZRange.Clamp(height);
    }
    
    private bool CanDrawOn(TileObject o)
    {
        if (_tilesWindow.ObjectMode && _emptyTileOnly)
        {
            if (o is StaticObject so)
            {
                if (MapManager.CanDrawStatic(so))
                {
                    return false;
                }
            }
            else if (o is VirtualLayerTile)
            {
                foreach (var so2 in MapManager.StaticsManager.Get(o.Tile.X, o.Tile.Y))
                {
                    if (so2.StaticTile.Z == o.Tile.Z && MapManager.CanDrawStatic(so2))
                    {
                        return false;
                    }
                }
            }
        }
        return true;
    }
    
    private int _sequenceIndex;

    private uint GetSequentialTileId(ushort x, ushort y)
    {
        if (AreaMode)
        {
            var width = Math.Abs(Area.X2 - Area.X1);

            var deltaX = Math.Abs(x - Area.X1);
            var deltaY = Math.Abs(y - Area.Y1);

            var sequenceIndex = deltaY * width + deltaX;

            sequenceIndex %= _tileSetValues.Count;

            return _tileSetValues[sequenceIndex];
        }
        var tileId = _tileSetValues[_sequenceIndex];

        if (Pressed)
        {
            _sequenceIndex++;
            if (_sequenceIndex >= _tileSetValues.Count)
            {
                _sequenceIndex = 0;
            }
        }
        else
        {
            _sequenceIndex = 0;
        }

        return tileId;
    }
}
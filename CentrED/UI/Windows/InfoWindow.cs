using System.Drawing;
using CentrED.Map;
using Hexa.NET.ImGui;
using static CentrED.CentrED;
using static CentrED.LangEntry;
using CentrED.Utils;

namespace CentrED.UI.Windows;

public class InfoWindow() : Window(true)
{
    public override string Name => App.Lang.Get(INFO_WINDOW) + "###Info";

    public override ImGuiWindowFlags WindowFlags => ImGuiWindowFlags.NoScrollWithMouse;

    public TileObject? Selected
    {
        get => _Selected;
        set
        {
            _Selected = value;

            // Clear current lists by default
            _otherTiles.Clear();
            _otherSelected = null;
            _otherTilesNames = Array.Empty<string?>();

            // Abort if nothing selected or client not running
            if (_Selected == null || !App.Client.Running)
                return;

            // Validate indices against current LandTiles dimensions
            var landTiles = App.MapManager.LandTiles;
            int w = landTiles.GetLength(0);
            int h = landTiles.GetLength(1);
            int x = _Selected.Tile.X;
            int y = _Selected.Tile.Y;

            if (x < 0 || y < 0 || x >= w || y >= h)
                return;

            // Safely gather tiles at the location
            var landTile = landTiles[x, y];
            if (landTile != null)
            {
                _otherTiles.Add(landTile);
            }
            var staticTiles = App.MapManager.StaticsManager.Get(x, y);
            if (staticTiles != null)
            {
                _otherTiles.AddRange(staticTiles);
            }
            _otherTilesNames = _otherTiles
                .Select(o => 
                    o is LandObject land
                        ? $"Land {land.Tile.Id.FormatId()}"
                    : o is StaticObject stat
                        ? $"Object {stat.Tile.Id.FormatId()}"
                    : o.Tile.ShortString()
                ).ToArray();
            UpdateSelectedOtherTile(0);
        }
    }

    private TileObject? _Selected;

    private List<TileObject> _otherTiles = [];
    private string?[] _otherTilesNames = [];
    private int _otherTileIndex;
    private TileObject? _otherSelected;
    
    protected override void InternalDraw()
    {
        if (_Selected == null) return;

        DrawTileInfo(_Selected);
        
        ImGui.SeparatorText($"{App.Lang.Get(ALL_TILES_AT)} {_Selected.Tile.X},{_Selected.Tile.Y}");
        if(ImGui.Combo("##OtherTiles", ref _otherTileIndex, _otherTilesNames, _otherTiles.Count))
        {
            UpdateSelectedOtherTile(_otherTileIndex);
            
        }
        if (ImGui.GetIO().MouseWheel != 0 && ImGui.IsItemHovered())
        {
            var incVal = ImGui.GetIO().MouseWheel > 0 ? -1 : 1;
            UpdateSelectedOtherTile(_otherTileIndex + incVal);
            ImGui.GetIO().MouseWheel = 0;
        }
        if (_otherSelected != null)
        {
            if (ImGui.Button(App.Lang.Get(APPLY_TOOL)))
            {
                App.MapManager.ActiveTool.Apply(_otherSelected);
            }
            DrawTileInfo(_otherSelected);
        }
    }

    private void UpdateSelectedOtherTile(int newIndex)
    {
        _otherTileIndex = newIndex;
        if (_otherTiles.Count == 0)
        {
            _otherTileIndex = 0;
            _otherSelected = null;
        }
        else {
            if (_otherTileIndex < 0)
                _otherTileIndex = 0;
            else if (_otherTileIndex >= _otherTiles.Count)
                _otherTileIndex = _otherTiles.Count - 1;
            
            _otherSelected = _otherTiles[_otherTileIndex];
        }
    }

    private void DrawTileInfo(TileObject? o)
    {
        if (o is LandObject lo)
        {
            var landTile = lo.Tile;
            ImGui.Text(App.Lang.Get(LAND));

            // Check if art exists before calling GetLand()
            var isArtValid = App.MapManager.UoFileManager.Arts.File.GetValidRefEntry(TileId.ToInt32OrInvalid(landTile.Id)).IsValid();
            uint artIndex = isArtValid ? landTile.Id : 0; // Fallback to UNUSED placeholder if no art
            var spriteInfo = App.MapManager.Arts.GetLand(artIndex);

            if (!App.UIManager.DrawImage(spriteInfo.Texture, spriteInfo.UV))
            {
                ImGui.TextColored(Themes.Readable(ImGuiColor.Red), App.Lang.Get(TEXTURE_NOT_FOUND));
            }
            var tileData = App.MapManager.GetLandData(landTile.Id);
            ImGui.TextUnformatted(tileData.Name ?? "");
            ImGui.Text($"X:{landTile.X} Y:{landTile.Y} Z:{landTile.Z}");
            ImGui.Text($"ID: {landTile.Id.FormatId()}");
            ImGui.Text(App.Lang.Get(FLAGS));
            ImGui.Text(tileData.Flags.ToString().Replace(", ", "\n"));
        }
        else if (o is StaticObject so)
        {
            var staticTile = so.StaticTile;
            ImGui.Text(App.Lang.Get(OBJECT));
            ref var indexEntry = ref App.MapManager.UoFileManager.Arts.File.GetValidRefEntry(TileId.ToInt32OrInvalid(staticTile.Id + TileId.MAX_LAND_INDEX));
            var spriteInfo = App.MapManager.Arts.GetArt((uint)(staticTile.Id + indexEntry.AnimOffset));
            if(spriteInfo.Texture != null)
            {
                var realBounds =  App.MapManager.Arts.GetRealArtBounds(staticTile.Id);
                App.UIManager.DrawImage
                (
                    spriteInfo.Texture,
                    new Rectangle(spriteInfo.UV.X + realBounds.X, spriteInfo.UV.Y + realBounds.Y, realBounds.Width, realBounds.Height)
                );
            }
            else
            {
                ImGui.TextColored(Themes.Readable(ImGuiColor.Red), App.Lang.Get(TEXTURE_NOT_FOUND));
            }
            var tileData = App.MapManager.GetStaticData(staticTile.Id);
            ImGui.TextUnformatted(tileData.Name ?? "");
            ImGui.Text($"X:{staticTile.X} Y:{staticTile.Y} Z:{staticTile.Z}");
            ImGui.Text($"ID: {staticTile.Id.FormatId()}");
            ImGui.Text($"{App.Lang.Get(HUE)}: {staticTile.Hue.FormatId()}");
            ImGui.Text($"{App.Lang.Get(HEIGHT)}: {tileData.Height}");
            ImGui.Text(App.Lang.Get(FLAGS));
            ImGui.Text(tileData.Flags.ToString().Replace(", ", "\n"));
        }
    }
}
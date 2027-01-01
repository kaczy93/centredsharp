using System.Diagnostics.CodeAnalysis;
using CentrED.Blueprints;
using CentrED.Client;
using CentrED.Network;
using CentrED.Renderer;
using CentrED.Renderer.Effects;
using CentrED.Tools;
using CentrED.UI.Windows;
using CentrED.Utils;
using ClassicUO.Assets;
using ClassicUO.Renderer.Arts;
using ClassicUO.Renderer.Texmaps;
using ClassicUO.Utility;
using FontStashSharp;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using static CentrED.CentrED;
using static CentrED.Constants;
using Color = System.Drawing.Color;
using FNARectangle = Microsoft.Xna.Framework.Rectangle;
using FNAColor = Microsoft.Xna.Framework.Color;
using FNAVector2 = Microsoft.Xna.Framework.Vector2;
using FNAVector3 = Microsoft.Xna.Framework.Vector3;
using Point = System.Drawing.Point;
using Rectangle = System.Drawing.Rectangle;
using Vector2 = System.Numerics.Vector2;
using Vector3 = System.Numerics.Vector3;
using Vector4 = System.Numerics.Vector4;

namespace CentrED.Map;

public class MapManager
{
    private readonly GraphicsDevice _gfxDevice;
    private readonly GameWindow _gameWindow;
    private readonly MapRenderer _mapRenderer;
    private readonly SpriteBatch _spriteBatch;
    private readonly Texture2D _background;
    private readonly FontSystem _fontSystem;

    private RenderTarget2D _selectionBuffer;
    public bool DebugDrawSelectionBuffer;
    private RenderTarget2D _lightMap;
    public bool DebugDrawLightMap;
    
    public MapEffect MapEffect { get; private set; }

    public UOFileManager UoFileManager { get; private set; }
    private AnimatedStaticsManager _animatedStaticsManager;
    public Art Arts;
    public Texmap Texmaps;
    public BlueprintManager BlueprintManager;

    internal List<Tool> Tools = [];
    private Tool _activeTool;

    public Tool ActiveTool
    {
        get => _activeTool;
        set
        {
            _activeTool.OnMouseLeave(Selected);
            _activeTool.OnDeactivated(Selected);
            _activeTool = value;
            _activeTool.OnActivated(Selected);
            _activeTool.OnMouseEnter(Selected);
        }
    }
    
    private readonly CentrEDClient Client;

    public ConfigValue<bool> LegacyMouseScroll = App.Config.Init("input.legacy_mouse_scroll", false);
    public ConfigValue<bool> ShowStairs = App.Workspace.Active.Init("filter.show_stairs", true);
    public ConfigValue<bool> ShowWater = App.Workspace.Active.Init("filter.show_water", true);
    public ConfigValue<bool> ShowWindow = App.Workspace.Active.Init("filter.show_window", true);
    public ConfigValue<bool> ShowFoliage = App.Workspace.Active.Init("filter.show_foliage", true);
    public ConfigValue<bool> ShowRoof = App.Workspace.Active.Init("filter.show_roof", true);
    public ConfigValue<bool> ShowWall = App.Workspace.Active.Init("filter.show_wall", true);
    public ConfigValue<bool> ShowSurface = App.Workspace.Active.Init("filter.show_surface", true);
    public ConfigValue<bool> ShowLand = App.Workspace.Active.Init("filter.show_land", true);
    public ConfigValue<bool> ShowStatics = App.Workspace.Active.Init("filter.show_statics", true);
    public ConfigValue<bool> ShowNoDraw = App.Workspace.Active.Init("filter.show_nodraw", false);
    public bool ShowVirtualLayer = false;
    public int VirtualLayerZ;
    public bool UseVirtualLayer = false;
    public ConfigValue<bool> PreferTexMaps = App.Workspace.Active.Init("view.prefer_tex_maps", false);
    public ConfigValue<bool> BrightHighlight = App.Workspace.Active.Init("view.bright_highlight", false);
    public ConfigValue<bool> WalkableSurfaces = App.Workspace.Active.Init("view.walkable_surfaces", false);
    public ConfigValue<bool> FlatView = App.Workspace.Active.Init("view.flat", false);
    public ConfigValue<bool> FlatShowHeight = App.Workspace.Active.Init("view.flat_show_height", false);
    public ConfigValue<bool> AnimatedStatics = App.Workspace.Active.Init("view.animated_statics", true);
    public ConfigValue<bool> ShowGrid = App.Workspace.Active.Init("view.terrain_grid", false);
    public ConfigValue<Vector4> VirtualLayerFillColor = App.Workspace.Active.Init("virtual_layer.fill_color", new Vector4(0.2f, 0.2f, 0.2f, 0.1f));
    public ConfigValue<Vector4> VirtualLayerBorderColor = App.Workspace.Active.Init("virtual_layer.border_color", new Vector4(1.0f, 1.0f, 1.0f, 1.0f));
    public ConfigValue<Vector4> TerrainGridFlatColor = App.Workspace.Active.Init("terrain_grid.flat_color", new Vector4(0.5f, 0.5f, 0.0f, 0.5f));
    public ConfigValue<Vector4> TerrainGridAngledColor = App.Workspace.Active.Init("terrain_grid.angled_color", new Vector4(1.0f, 1.0f, 1.0f, 1.0f));
    public bool DebugLogging;
    public bool DebugInvalidTiles;

    public readonly Camera Camera = new();

    private DepthStencilState _DepthStencilState = new()
    {
        DepthBufferEnable = true,
        DepthBufferWriteEnable = true,
        DepthBufferFunction = CompareFunction.Less,
        StencilEnable = false
    };

    public ConfigValue<int> MinZ = App.Workspace.Active.Init("filter.min_z", (int)ZRange.MIN);
    public ConfigValue<int> MaxZ = App.Workspace.Active.Init("filter.max_z", (int)ZRange.MAX);

    public ConfigValue<SortedSet<uint>> ObjectIdFilter = App.Workspace.Active.Init("filter.object_id.values", new SortedSet<uint>());
    public ConfigValue<bool> ObjectIdFilterEnabled = App.Workspace.Active.Init("filter.object_id.enabled", false);
    public ConfigValue<bool> ObjectIdFilterInclusive = App.Workspace.Active.Init("filter.object_id.inclusive", true);
    public ConfigValue<SortedSet<int>> ObjectHueFilter = App.Workspace.Active.Init("filter.object_hue.values", new SortedSet<int>());
    public ConfigValue<bool> ObjectHueFilterEnabled = App.Workspace.Active.Init("filter.object_hue.enabled", false);
    public ConfigValue<bool> ObjectHueFilterInclusive = App.Workspace.Active.Init("filter.object_hue.inclusive", true);
    public HashSet<LandObject> _ToRecalculate = new();

    public List<uint> ValidLandIds { get; } = [];
    public List<uint> ValidStaticIds { get; } = [];

    public MapManager(GraphicsDevice gd, GameWindow window)
    {
        _gfxDevice = gd;
        _gameWindow = window;
        
        MapEffect = new MapEffect(gd);
        ApplyEffectColors();
        _mapRenderer = new MapRenderer(gd, window);
        _spriteBatch = new SpriteBatch(gd);
        ImageOverlay = new ImageOverlay(gd);
        _fontSystem = new FontSystem();
        
        _fontSystem.AddFont(File.ReadAllBytes("roboto.ttf"));
        
        using (var fileStream = File.OpenRead("background.png"))
        {
            _background = Texture2D.FromStream(gd, fileStream);
        }
        
        Client = App.Client;
        Client.Connected += OnConnected;
        Client.Disconnected += OnDisconnected;
        EnableBlockLoading();
        Client.LandTileReplaced += OnLandTileReplaced;
        Client.LandTileElevated += OnLandTileElevated;
        Client.StaticTileAdded += StaticsManager.Add;
        Client.StaticTileRemoved += StaticsManager.Remove;
        Client.StaticTileMoved += StaticsManager.Move;
        Client.StaticTileElevated += StaticsManager.Elevate;
        Client.StaticTileHued += HueStatic;
        Client.AfterStaticChanged += AfterStaticChanged;
        Client.Moved += (x, y) => TilePosition = new Point(x,y);
        #if DEBUG
        Client.LoggedDebug += Console.WriteLine;
        Client.LoggedInfo += Console.WriteLine;
        Client.LoggedWarn += Console.WriteLine;
        Client.LoggedError += Console.WriteLine;
        #endif
        
        Tools.Add(new SelectTool()); //Select tool have to be first!
        Tools.Add(new DrawTool());
        Tools.Add(new MoveTool());
        Tools.Add(new ElevateTool());
        Tools.Add(new DeleteTool());
        Tools.Add(new HueTool());
        Tools.Add(new LandBrushTool());
        Tools.Add(new MeshEditTool());
        Tools.Add(new AltitudeGradientTool());
        Tools.Add(new CoastlineTool());
        Tools.Add(new WallTool());

        Tools.ForEach(t => t.PostConstruct(this));
        App.Workspace.Changed += OnWorkspaceChanged;

        _activeTool = Tools[0];
        OnWindowsResized(window);
    }
    
    private void OnConnected()
    {
        LandTiles = new LandObject[Client.WidthInTiles, Client.HeightInTiles];
        StaticsManager.Initialize(Client.WidthInTiles, Client.HeightInTiles);
        VirtualLayer.Width = Client.WidthInTiles;
        VirtualLayer.Height = Client.HeightInTiles;
    }

    private void OnDisconnected()
    {
        Reset();
    }

    public void EnableBlockLoading()
    {
        Client.BlockLoaded += OnBlockLoaded;
        Client.BlockUnloaded += OnBlockUnloaded;
    }

    public void DisableBlockLoading()
    {
        Client.BlockLoaded -= OnBlockLoaded;
        Client.BlockUnloaded -= OnBlockUnloaded;
    }

    private void OnBlockLoaded(Block block)
    {
        ClearBlock(block);
        foreach (var landTile in block.LandBlock.Tiles)
        {
            AddTile(landTile);
        }
        foreach (var staticTile in block.StaticBlock.AllTiles())
        {
            StaticsManager.Add(staticTile);
        }
        //Recalculate tiles one and two tiles away from block, to fix corners and normals
        var landBlock = block.LandBlock;
        var minTileX = landBlock.X * 8;
        var maxTileX = minTileX + 7;
        var minTileY = landBlock.Y * 8;
        var maxTileY = minTileY + 7;
        for (var x = minTileX - 2; x <= maxTileX + 2; x++)
        {
            for (var y = minTileY - 2; y <= maxTileY + 2; y++)
            {
                if (!Client.IsValidX(x) || !Client.IsValidY(y))
                    continue;
                var tile = LandTiles?[x, y];
                if (tile != null)
                {
                    _ToRecalculate.Add(tile);
                }
            }
        }

        UpdateLights();
    }

    private void OnBlockUnloaded(Block block)
    {
        var tile = block.LandBlock.Tiles[0];
        if (ViewRange.Contains(tile.X, tile.Y))
        {
            return;
        }
        foreach (var landTile in block.LandBlock.Tiles)
        {
            RemoveTiles(landTile.X, landTile.Y);
        }
        block.Disposed = true;
    }

    private void OnLandTileReplaced(LandTile tile, uint newId, short newZ)
    {
        var landTile = LandTiles[tile.X, tile.Y];
        if (landTile != null)
        {
            _ToRecalculate.Add(landTile);
        }
    }

    public void OnLandTileElevated(LandTile tile, short newZ)
    {
        for (int x = -2; x < 2; x++)
        {
            for (int y = -2; y < 2; y++)
            {
                var newX = tile.X + x;
                var newY = tile.Y + y;
                if (!Client.IsValidX(newX) || !Client.IsValidY(newY))
                    continue;

                var landObject = LandTiles[newX, newY];
                if (landObject != null)
                {
                    _ToRecalculate.Add(landObject);
                }
            }
        }
    }
    
    private void HueStatic(StaticTile tile, ushort newHue)
    {
        StaticsManager.Get(tile)?.UpdateHue(newHue);
    }
    
    private void AfterStaticChanged(StaticTile tile)
    {
        foreach (var staticObject in StaticsManager.Get(tile.X, tile.Y))
        {
            staticObject.UpdateDepthOffset();
        }
    }

    private void AddTile(LandTile landTile)
    {
        var lo = new LandObject(landTile);
        LandTiles[landTile.X, landTile.Y] = lo;
        LandTilesIdDictionary.Add(lo.ObjectId, lo);
        LandTilesCount++;
    }

    public void ReloadShader()
    {
        if(File.Exists("MapEffect.fxc"))
        {
            MapEffect = new MapEffect(_gfxDevice, File.ReadAllBytes("MapEffect.fxc"));
            ApplyEffectColors();
        }
    }

    public void ApplyEffectColors()
    {
        MapEffect.VirtualLayerFillColor = ToXna(VirtualLayerFillColor.Value);
        MapEffect.VirtualLayerBorderColor = ToXna(VirtualLayerBorderColor.Value);
        MapEffect.TerrainGridFlatColor = ToXna(TerrainGridFlatColor.Value);
        MapEffect.TerrainGridAngledColor = ToXna(TerrainGridAngledColor.Value);
    }

    private static Microsoft.Xna.Framework.Vector4 ToXna(Vector4 v) => new(v.X, v.Y, v.Z, v.W);

    private void OnWorkspaceChanged()
    {
        ApplyEffectColors();
        App.Lights.UpdateGlobalLight();
        UpdateLights();
        UpdateAllTiles();
        ImageOverlay.LoadImage(_gfxDevice);
    }

    public void Load(string clientPath)
    {
        var tiledataFile = Path.Combine(clientPath, "tiledata.mul");
        var clientVersion = new FileInfo(tiledataFile).Length switch
        {
            >= 3188736 => ClientVersion.CV_7090,
            >= 1644544 => ClientVersion.CV_7000,
            _ => ClientVersion.CV_6000
        };
        UoFileManager = new UOFileManager(clientVersion, clientPath);
        //We don't UoFileManager.Load() as we don't need all the assets
        UoFileManager.Arts.Load();
        UoFileManager.Hues.Load();
        UoFileManager.TileData.Load();
        UoFileManager.Texmaps.Load();
        UoFileManager.AnimData.Load();
        UoFileManager.Lights.Load();
        UoFileManager.Multis.Load();
        
        _animatedStaticsManager = new AnimatedStaticsManager();
        _animatedStaticsManager.Initialize();
        Arts = new Art(UoFileManager.Arts, UoFileManager.Hues, _gfxDevice);
        Texmaps = new Texmap(UoFileManager.Texmaps, _gfxDevice);
        HuesManager.Load(_gfxDevice);
        App.Lights.Load(_gfxDevice);

        var tdl = UoFileManager.TileData;
        ValidLandIds.Clear();
        for (var i = 0; i < tdl.LandData.Length; i++)
        {
            var isArtValid = App.MapManager.UoFileManager.Arts.File.GetValidRefEntry(i).IsValid();

            var texId = tdl.LandData[i].TexID;
            var isTexValid = App.MapManager.UoFileManager.Texmaps.File.GetValidRefEntry(texId).IsValid();

            // Only show tiles if art OR texture is valid
            if (isArtValid || isTexValid)
            {
                ValidLandIds.Add((uint)i);
            }
        }
        ValidStaticIds.Clear();
        for (var i = 0; i < tdl.StaticData.Length; i++)
        {
            if (UoFileManager.Arts.File.GetValidRefEntry(i + TileId.MAX_LAND_INDEX).IsValid())
            {
                ValidStaticIds.Add((uint)i);
            }
        }
        var landTileData = tdl.LandData.Select(ltd => new TileDataLand((ulong)ltd.Flags, ltd.TexID, ltd.Name)).ToArray();
        var staticTileData = tdl.StaticData.Select(std => new TileDataStatic((ulong)std.Flags, std.Weight, std.Layer, std.Count, std.AnimID, std.Hue, std.LightIndex, std.Height, std.Name)).ToArray(); 
        Client.InitTileData(landTileData, staticTileData);

        BlueprintManager = new BlueprintManager(UoFileManager.Multis);
        BlueprintManager.Load();
    }

    public Vector2 Position
    {
        get => new(Camera.Position.X, Camera.Position.Y);
        set
        {
            Camera.Position.X = value.X;
            Camera.Position.Y = value.Y;
            Client.InternalSetPos((ushort)(value.X / TILE_SIZE), (ushort)(value.Y / TILE_SIZE));
        }
    }

    public void Move(float xDelta, float yDelta)
    {
        var oldPos = (Position.X, Position.Y);
        Position = new Vector2(oldPos.X + xDelta, oldPos.Y + yDelta);
    }

    public Point TilePosition
    {
        get => new(Client.X, Client.Y);
        set
        {
            Camera.Position.X = value.X * TILE_SIZE;
            Camera.Position.Y = value.Y * TILE_SIZE;
            Client.InternalSetPos((ushort)value.X, (ushort)value.Y);
        }
    }

    public static Vector2 ScreenToMapCoordinates(float x, float y)
    {
        return new Vector2(x * RSQRT2 - y * -RSQRT2, x * -RSQRT2 + y * RSQRT2);
    }

    private Dictionary<int, TileObject> LandTilesIdDictionary = new();
    
    public LandObject?[,] LandTiles;
    public int LandTilesCount;
    public Dictionary<LandObject, LandObject> GhostLandTiles = new();

    public StaticsManager StaticsManager = new();
    public VirtualLayerObject VirtualLayer = VirtualLayerObject.Instance; //Used for drawing
    public readonly ImageOverlay ImageOverlay;

    public void UpdateAllTiles()
    {
        foreach (var tile in LandTilesIdDictionary.Values)
        {
            if (tile is LandObject lo)
            {
                lo.Update();
            }
        }
        StaticsManager.UpdateAll();
    }

    public LandTile? GetLandTile(int x, int y)
    {
        if (!Client.IsValidX(x) || !Client.IsValidY(y))
        {
            return null;
        }
        var realLandTile = LandTiles[x, y];
        if (realLandTile == null)
            return null;
        if (GhostLandTiles.TryGetValue(realLandTile, out var ghostLandTile))
        {
            return ghostLandTile.LandTile;
        }
        return realLandTile.LandTile;
    }

    public bool TryGetLandTile(int x, int y, [MaybeNullWhen(false)] out LandTile result)
    {
        result = GetLandTile(x, y);
        return result != null;
    }

    public void ClearBlock(Block block)
    {
        var minX = block.LandBlock.X * 8;
        var maxX = minX + 8;
        var minY = block.LandBlock.Y * 8;
        var maxY = minY + 8;
        for (var x = minX; x < maxX; x++)
        {
            for (var y = minY; y < maxY; y++)
            {
                RemoveTiles((ushort)x, (ushort)y);
            }
        }
    }

    public void RemoveTiles(ushort x, ushort y)
    {
        var lo = LandTiles[x, y];
        if (lo != null)
        {
            LandTiles[x, y] = null;
            LandTilesIdDictionary.Remove(lo.ObjectId);
            LandTilesCount--;
        }
        StaticsManager.Remove(x, y);
    }

    public IEnumerable<TileObject> GetTiles(TileObject? t1, TileObject? t2, bool topTilesOnly)
    {
        if (t1 == null || t2 == null)
            yield break;
        var mx = t1.Tile.X < t2.Tile.X ? (t1.Tile.X, t2.Tile.X) : (t2.Tile.X, t1.Tile.X);
        var my = t1.Tile.Y < t2.Tile.Y ? (t1.Tile.Y, t2.Tile.Y) : (t2.Tile.Y, t1.Tile.Y);
        for (var x = mx.Item1; x <= mx.Item2; x++)
        {
            for (var y = my.Item1; y <= my.Item2; y++)
            {
                if (UseVirtualLayer)
                {
                    yield return new VirtualLayerTile(x, y, (short)VirtualLayerZ);
                }
                else
                {
                    var staticTiles = StaticsManager.Get(x, y).Where(CanDrawStatic);
                    if (topTilesOnly)
                    {
                        var topTile = staticTiles.LastOrDefault();
                        if (topTile != null)
                        {
                            yield return topTile;
                            continue;
                        }
                    }
                    else
                    {
                        foreach (var tile in staticTiles)
                        {
                            yield return tile;
                        }
                    }
                    var landTile = LandTiles[x, y];
                    if (landTile != null && CanDrawLand(landTile))
                    {
                        yield return landTile;
                    }
                }
            }
        }
    }
    
    private MouseState _prevMouseState = Mouse.GetState();
    private bool _IsMouseDragging;
    public RectU16 ViewRange { get; private set; }

    public void Update(GameTime gameTime, bool isActive, bool processMouse, bool processKeyboard)
    {
        if (App.Closing)
            return;
        
        var windowSize = _gameWindow.ClientBounds;
        if (windowSize is { Width: > 0, Height: > 0 } &&
            (windowSize.Width != Camera.ScreenSize.Width || windowSize.Height != Camera.ScreenSize.Height))
            OnWindowsResized(_gameWindow);
        
        if (App.Client.ServerState != ServerState.Running)
            return;
        
        HistoryLabels.Update();
        App.UIManager.GetWindow<HistoryWindow>().UpdateSelection();
        
        Metrics.Start("UpdateMap");
        var mouseState = Mouse.GetState();
        if (processMouse)
        {
            if (Client.Running)
            {
                if (PrevSelected != Selected)
                {
                    if (DebugLogging)
                    {
                        Console.WriteLine($"New selected: {Selected?.Tile}");
                    }
                    ActiveTool.OnMouseLeave(PrevSelected);
                    PrevSelected = Selected;
                    ActiveTool.OnMouseEnter(Selected);
                }
            }
            if (isActive)
            {
                if (Selected != null)
                {
                    if (_prevMouseState.LeftButton == ButtonState.Released && mouseState.LeftButton == ButtonState.Pressed)
                    {
                        ActiveTool.OnMousePressed(Selected);
                    }
                }
                if (_prevMouseState.LeftButton == ButtonState.Pressed && mouseState.LeftButton == ButtonState.Released)
                {
                    ActiveTool.OnMouseReleased(Selected);
                    ActiveTool.OnMouseLeave(Selected); //Make sure that we leave tile to clear any ghosts
                    Selected = null; //Very dirty way to retrigger OnMouseEnter() after something presumably changed
                }
                if (mouseState.RightButton == ButtonState.Pressed)
                {
                    var mouseDelta = new Vector2(_prevMouseState.X - mouseState.X, _prevMouseState.Y - mouseState.Y);
                    if (mouseDelta != Vector2.Zero)
                    {
                        var moveOffset = ScreenToMapCoordinates(mouseDelta.X, mouseDelta.Y) / Camera.Zoom;
                        Move(moveOffset.X, moveOffset.Y);
                        _IsMouseDragging = true;
                    }
                }
                if (mouseState.RightButton == ButtonState.Released)
                {
                    if (_IsMouseDragging)
                    {
                        _IsMouseDragging = false;
                    }
                    else if (!_IsMouseDragging && _prevMouseState.RightButton == ButtonState.Pressed)
                    {
                        App.UIManager.OpenContextMenu(RealSelected);
                    }
                }
                if (mouseState.MiddleButton == ButtonState.Pressed)
                {
                    var mouseDelta = new Vector2(_prevMouseState.X - mouseState.X, _prevMouseState.Y - mouseState.Y);
                    if (mouseDelta != Vector2.Zero)
                    {
                        var mod = 0.5f;
                        Camera.Pitch -= mouseDelta.Y * mod;
                        Camera.Roll += mouseDelta.X * mod;
                    }
                }
                if (mouseState.ScrollWheelValue != _prevMouseState.ScrollWheelValue)
                {
                    var scrollDelta = (mouseState.ScrollWheelValue - _prevMouseState.ScrollWheelValue) / 1200f;
                    if (LegacyMouseScroll.Value ^ (App.Keymap.IsKeyDown(Keys.LeftControl) || App.Keymap.IsKeyDown(Keys.RightControl)))
                    {
                        if (Selected != null)
                            Selected.Tile.Z = ZRange.Clamp(Selected.Tile.Z + (int)(scrollDelta * 10));
                    }
                    else
                    {
                        Camera.ZoomIn(scrollDelta);
                    }
                }
            }
            else
            {
                ActiveTool.OnMouseReleased(Selected);
            }
        }
        else
        {
            ActiveTool.OnMouseLeave(PrevSelected);
            ActiveTool.OnMouseReleased(PrevSelected);
            Selected = null;
        }
        _prevMouseState = mouseState;

        if (processKeyboard)
        {
            foreach (var key in App.Keymap.GetKeysReleased())
            {
                ActiveTool.OnKeyReleased(key);
            }
            if (isActive)
            {
                var delta = App.Keymap.IsKeyDown(Keys.LeftShift) ? 30 : 10;

                foreach (var key in App.Keymap.GetKeysPressed())
                {
                    ActiveTool.OnKeyPressed(key);
                }

                if (mouseState.LeftButton == ButtonState.Released)
                {
                    foreach (var tool in Tools)
                    {
                        if (App.Keymap.IsKeyPressed(tool.Shortcut))
                        {
                            if (tool == ActiveTool)
                                tool.OpenPopup();
                            else
                            {
                                tool.ClosePopup();
                                ActiveTool = tool;
                            }
                            break;
                        }
                    }
                }
                if (App.Keymap.ToggleAnimatedStatics.IsPressed())
                {
                    AnimatedStatics.Value = !AnimatedStatics.Value;
                }
                if (App.Keymap.Minimap.IsPressed())
                {
                    var minimapWindow = App.UIManager.GetWindow<MinimapWindow>();
                    minimapWindow.Show = !minimapWindow.Show;
                }
                else
                {
                    if (App.Keymap.IsKeyDown(Keys.LeftControl) || App.Keymap.IsKeyDown(Keys.RightControl))
                    {
                        if (App.Keymap.IsKeyDown(Keys.LeftShift) || App.Keymap.IsKeyDown(Keys.RightShift))
                        {
                            if (App.Keymap.IsKeyPressed(Keys.Z))
                            {
                                HistoryLabels.Redo();
                            }
                        }
                        else if (App.Keymap.IsKeyPressed(Keys.Z))
                        {
                            if (!ActiveTool.HandlesUndo)
                            {
                                HistoryLabels.Undo();
                            }
                        }

                        if (App.Keymap.IsKeyPressed(Keys.R))
                        {
                            Reset();
                        }
                        if (App.Keymap.IsKeyPressed(Keys.W))
                        {
                            WalkableSurfaces.Value = !WalkableSurfaces.Value;
                        }
                        if (App.Keymap.IsKeyPressed(Keys.F))
                        {
                            FlatView.Value = !FlatView.Value;
                            UpdateAllTiles();
                        }
                        if (App.Keymap.IsKeyPressed(Keys.H))
                        {
                            FlatShowHeight.Value = !FlatShowHeight.Value;
                        }
                        if (App.Keymap.IsKeyPressed(Keys.G))
                        {
                            ShowGrid.Value = !ShowGrid.Value;
                        }
                    }
                    else
                    {
                        if (App.Keymap.IsKeyPressed(Keys.Escape))
                        {
                            Camera.ResetCamera();
                        }
                        if (App.Keymap.MoveLeft.IsDown())
                        {
                            Move(-delta, delta);
                        }
                        if (App.Keymap.MoveRight.IsDown())
                        {
                            Move(delta, -delta);
                        }
                        if (App.Keymap.MoveUp.IsDown())
                        {
                            Move(-delta, -delta);
                        }
                        if (App.Keymap.MoveDown.IsDown())
                        {
                            Move(delta, delta);
                        }
                    }
                }
            }
        }

        Camera.Update();
        if (Client.Running)
        {
            var newViewRange = CalculateViewRange(Camera);
            if (ViewRange != newViewRange)
            {
                ViewRange = newViewRange;
                Client.RequestBlocks(ViewRange);
            }
        }
        else
        {
            ViewRange = default;
        }
        if (Client.Running && AnimatedStatics.Value)
        {
            _animatedStaticsManager.Process(gameTime);
            foreach (var animatedStaticTile in StaticsManager.AnimatedTiles)
            {
                animatedStaticTile.UpdateId();
                animatedStaticTile.Update();
            }
        }
        foreach (var landObject in _ToRecalculate)
        {
            if (GhostLandTiles.TryGetValue(landObject, out var ghostLandObject))
            {
                ghostLandObject.Update();
            }
            landObject.Update();
        }
        _ToRecalculate.Clear();
        Metrics.Stop("UpdateMap");
    }

    public void Reset()
    {
        LandTilesCount = 0;
        
        LandTiles = new LandObject[Client.Width * 8, Client.Height * 8];
        LandTilesIdDictionary.Clear();
        PrevSelected = null;
        Selected = null;
        RealSelected = null;
        GhostLandTiles.Clear();
        StaticsManager.Clear();
        ViewRange = default;
        Client.ResetCache();
    }

    public void UpdateLights()
    {
        foreach (var light in StaticsManager.LightTiles.Values)
        {
            light.Update();   
        }
    }

    private TileObject? PrevSelected;
    public TileObject? Selected { get; private set; }
    public TileObject? RealSelected { get; private set; }

    private void UpdateMouseSelection(int x, int y)
    {
        if (!_selectionBuffer.Bounds.Contains(x, y))
        {
            RealSelected = null;
        }
        else if (App.UIManager.IsOverUI(x, y))
        {
            RealSelected = null;
        }
        else
        {
            var pixels = new FNAColor[1];
            _selectionBuffer.GetData(0, new Microsoft.Xna.Framework.Rectangle(x, y, 1, 1), pixels, 0, 1);
            var pixel = pixels[0];
            var selectedIndex = pixel.R | (pixel.G << 8) | (pixel.B << 16);
            if (selectedIndex < 1)
                RealSelected = null;
            else
                RealSelected = LandTilesIdDictionary.TryGetValue(selectedIndex, out var lo) ? lo : StaticsManager.Get(selectedIndex);
        }
        
        Selected = RealSelected;
        
        if (UseVirtualLayer)
        {
            var z = FlatView.Value ? 0 : VirtualLayerZ;
            var virtualLayerPos = Unproject(x, y, z);
            var newX = (ushort)Math.Clamp(virtualLayerPos.X + 1, 0, Client.Width * 8 - 1);
            var newY = (ushort)Math.Clamp(virtualLayerPos.Y + 1, 0, Client.Height * 8 - 1);
            if (newX != PrevSelected?.Tile.X || newY != PrevSelected.Tile.Y)
            {
                Selected = new VirtualLayerTile(newX, newY, (short)z);
            }
            else
                Selected = PrevSelected;
        }
    }

    private RectU16 CalculateViewRange(Camera camera)
    {
        float zoom = camera.Zoom;
        int screenWidth = camera.ScreenSize.Width;
        int screenHeight = camera.ScreenSize.Height;
        
        // Calculate the size of the drawing diamond in pixels
        // Default is 2.0f, but 2.6f gives smaller viewrange without any visible problems 
        float screenDiamondDiagonal = (screenWidth + screenHeight) / zoom / 2.6f;
        
        Vector3 center = camera.Position;
        
        // Render a few extra rows at the top to deal with things at lower z
        var minTileX = Client.ClampX((int)((center.X - screenDiamondDiagonal) / TILE_SIZE - 8));
        var minTileY = Client.ClampY((int)((center.Y - screenDiamondDiagonal) / TILE_SIZE - 8));
        
        // Render a few extra rows at the bottom to deal with things at higher z
        var maxTileX = Client.ClampX((int)((center.X + screenDiamondDiagonal) / TILE_SIZE + 8));
        var maxTileY = Client.ClampY((int)((center.Y + screenDiamondDiagonal) / TILE_SIZE + 8));
        
        return new RectU16(minTileX, minTileY, maxTileX, maxTileY);
    }

    public Vector3 Unproject(int x, int y, int z)
    {
        var worldPoint = _gfxDevice.Viewport.Unproject
        (
            new FNAVector3(x, y, -(z / 384f) + 0.5f),
            Camera.FnaWorldViewProj,
            Matrix.Identity,
            Matrix.Identity
        );
        return new Vector3
        (
            worldPoint.X / TILE_SIZE,
            worldPoint.Y / TILE_SIZE,
            worldPoint.Z / TILE_Z_SCALE
        );
    }

    public bool CanDrawLand(LandObject lo)
    {
        if(!ShowLand.Value || (lo.Tile.Id <= 2 && !ShowNoDraw.Value))
            return false;
        return WithinZRange(lo.Tile.Z);
    }

    // Tiles hidden by the view filter are read-only for tools; the virtual layer is always editable.
    public bool CanEdit(TileObject? o) => o switch
    {
        LandObject lo => CanDrawLand(lo),
        StaticObject so => CanDrawStatic(so),
        _ => true,
    };

    // An id without tiledata has no flags, no height and no name
    public StaticTiles GetStaticData(uint id)
    {
        var data = UoFileManager.TileData.StaticData;
        return id < data.Length ? data[id] : default;
    }

    public bool IsValidLandId(uint id) => id < UoFileManager.TileData.LandData.Length;

    public LandTiles GetLandData(uint id)
    {
        return IsValidLandId(id) ? UoFileManager.TileData.LandData[id] : default;
    }

    public bool CanDrawStatic(StaticObject so)
    {
        var tile = so.StaticTile;
        var id = tile.Id;
        if (id >= UoFileManager.TileData.StaticData.Length)
            return false;

        ref StaticTiles data = ref UoFileManager.TileData.StaticData[id];

        // Outlands specific
        // if ((data.Flags & TileFlag.NoDraw) != 0)
        //     return false;
        if((!ShowWall.Value && data.IsWall) || 
           (!ShowSurface.Value && data.IsSurface) || 
           (!ShowFoliage.Value && data.IsFoliage) || 
           (!ShowRoof.Value && data.IsRoof) || 
           (!ShowWindow.Value && data.IsWindow) || 
           (!ShowWater.Value && data.IsWet) || 
           (!ShowStairs.Value && data.IsBridge) )  
            return false;
        
        if (!ShowNoDraw.Value)
        {
            switch (id)
            {
                case 0x0001:
                case 0x21BC:
                case 0x63D3: return false;

                case 0x9E4C:
                case 0x9E64:
                case 0x9E65:
                case 0x9E7D: return (data.Flags & TileFlag.Background) == 0 
                            // && (data.Flags & TileFlag.NoDraw) == 0 // Outlands specific
                            && (data.Flags & TileFlag.Surface) == 0;

                case 0x2198:
                case 0x2199:
                case 0x21A0:
                case 0x21A1:
                case 0x21A2:
                case 0x21A3:
                case 0x21A4: return false;
            }
        }
        if (!Client.IsValidX(tile.X) || !Client.IsValidY(tile.Y))
        {
            return false;
        }
        if (!ShowStatics.Value)
            return false;
        
        var landTile = LandTiles[tile.X, tile.Y];
        if (!WithinZRange(tile.Z) || !FlatView.Value && landTile != null && CanDrawLand(landTile) && 
            WithinZRange(landTile.Tile.Z) && landTile.AverageZ() >= tile.PriorityZ + 5)
            return false;

        var show = so.Visible;
        
        if(show && ObjectIdFilterEnabled.Value)
        {
            show &= !(ObjectIdFilterInclusive.Value ^ ObjectIdFilter.Value.Contains(id));
        }
        if(show && ObjectHueFilterEnabled.Value)
        {
            show &= !(ObjectHueFilterInclusive.Value ^ ObjectHueFilter.Value.Contains(tile.Hue));
        }
        return show;
    }

    private static Vector4 NonWalkableHue = HuesManager.Instance.GetRGBVector(Color.FromArgb(50, 0, 0));
    private static Vector4 WalkableHue = HuesManager.Instance.GetRGBVector(Color.FromArgb(0, 50, 0));
    private static Vector4 HistoryHue = HuesManager.Instance.GetRGBVector(Color.FromArgb(13, 115, 26));
    public Vector4 GhostLandTilesHue = Vector4.Zero;
    
    private const int PERSON_HEIGHT = 16;
    private const int STEP_HEIGHT = 2;

    //NoDraw tiles?
    public static bool IsIgnoredLand(uint id) => id == 2 || id == 0x1DB || id >= 0x1AE && id <= 0x1B5;

    private static int CalcHeight(ref StaticTiles data) => data.IsBridge ? data.Height / 2 : data.Height;

    private (int low, int center) GetLandZ(LandTile tile)
    {
        int getZ(int x, int y) => TryGetLandTile(x, y, out var t) ? t.Z : tile.Z;

        int zTop = tile.Z;
        int zRight = getZ(tile.X + 1, tile.Y);
        int zLeft = getZ(tile.X, tile.Y + 1);
        int zBottom = getZ(tile.X + 1, tile.Y + 1);

        var low = Math.Min(Math.Min(zTop, zRight), Math.Min(zLeft, zBottom));
        var center = Math.Abs(zTop - zBottom) > Math.Abs(zLeft - zRight) ? (zLeft + zRight) >> 1 : (zTop + zBottom) >> 1;
        return (low, center);
    }

    private bool IsClear(ushort x, ushort y, int ourZ, int ourTop)
    {
        var staticObjects = StaticsManager.Get(x, y);
        
        foreach (var so in staticObjects)
        {
            var tile = so.StaticTile;
            var data = GetStaticData(tile.Id);
            if (!data.IsImpassable && !data.IsSurface)
                continue;
            if (tile.Z + CalcHeight(ref data) > ourZ && ourTop > tile.Z)
                return false;
        }
        return true;
    }

    public bool IsWalkable(LandObject lo)
    {
        if (lo.Walkable.HasValue)
            return lo.Walkable.Value;

        var landTile = lo.LandTile;
        if (IsIgnoredLand(landTile.Id) || GetLandData(landTile.Id).IsImpassable)
            return false;

        var (_, center) = GetLandZ(landTile);
        return IsClear(landTile.X, landTile.Y, center, center + PERSON_HEIGHT);
    }

    public bool IsWalkable(StaticObject so)
    {
        if (so.Walkable.HasValue)
            return so.Walkable.Value;

        var tile = so.StaticTile;
        var data = GetStaticData(tile.Id);
        if (!data.IsSurface || data.IsImpassable)
            return false;

        var ourZ = tile.Z + CalcHeight(ref data);
        var ourTop = ourZ + PERSON_HEIGHT;

        if (TryGetLandTile(tile.X, tile.Y, out var landTile) && !IsIgnoredLand(landTile.Id))
        {
            var (landLow, landCenter) = GetLandZ(landTile);
            var landCheck = tile.Z + Math.Min((int)data.Height, STEP_HEIGHT);
            if (landCheck < landCenter && landCenter > ourZ && ourTop > landLow)
                return false;
        }

        return IsClear(tile.X, tile.Y, ourZ, ourTop);
    }

    private bool WithinZRange(short z)
    {
        return z >= MinZ.Value && z <= MaxZ.Value;
    }

    private bool DrawStatic(StaticObject so, Vector4 hueOverride = default)
    {
        if (!CanDrawStatic(so))
            return false;
        
        _mapRenderer.DrawMapObject(so, hueOverride);
        return true;
    }
    
    private void DrawLand(LandObject lo, Vector4 hueOverride = default)
    {
        var landTile = lo.LandTile;
        if (!IsValidLandId(landTile.Id))
            return;
        if (!CanDrawLand(lo))
            return;

        _mapRenderer.DrawMapObject(lo, hueOverride);
    }

    public void Draw()
    {
        Metrics.Start("DrawMap");
        if (!Client.Running || App.Closing)
        {
            DrawBackground();
            return;
        }
        Metrics.Measure("DrawSelection", DrawSelectionBuffer);
        Metrics.Start("GetMouseSelection");
        UpdateMouseSelection(_prevMouseState.X, _prevMouseState.Y);
        Metrics.Stop("GetMouseSelection");
        if (DebugDrawSelectionBuffer)
            return;
        
        Metrics.Measure("DrawLights", () => DrawLights(Camera));
        if (DebugDrawLightMap)
            return;
        
        _mapRenderer.SetRenderTarget(null);
        Metrics.Measure("DrawImageOverlayBelow", () => DrawImageOverlay(false));
        Metrics.Measure("DrawLand", () => DrawLand(Camera, ViewRange));
        Metrics.Start("DrawLandGrid");
        if (ShowGrid.Value)
        {
            DrawLand(Camera, ViewRange, "TerrainGrid");
        }
        Metrics.Stop("DrawLandGrid");
        Metrics.Measure("DrawLandHeight", DrawLandHeight);
        Metrics.Measure("DrawStatics", () => DrawStatics(Camera, ViewRange));
        Metrics.Measure("DrawImageOverlayAbove", () => DrawImageOverlay(true));
        Metrics.Measure("ApplyLights", ApplyLights);
        Metrics.Measure("DrawVirtualLayer", DrawVirtualLayer);
        Metrics.Stop("DrawMap");    
    }

    public void AfterDraw()
    {
        if (Export)
        {
            ExportImage();
            Export = false;
        }
    }

    private void DrawBackground()
    {
        _mapRenderer.SetRenderTarget(null);
        _gfxDevice.Clear(FNAColor.Black);
        _gfxDevice.BlendState = BlendState.AlphaBlend;
        _spriteBatch.Begin();
        var windowRect = _gameWindow.ClientBounds;
        var backgroundRect = new FNARectangle
        (
            windowRect.Width / 2 - _background.Width / 2,
            windowRect.Height / 2 - _background.Height / 2,
            _background.Width,
            _background.Height
        );
        _spriteBatch.Draw(_background, backgroundRect, FNAColor.White);
        _spriteBatch.End();
    }

    private void DrawSelectionBuffer()
    {
        MapEffect.WorldViewProj = Camera.FnaWorldViewProj;
        MapEffect.CurrentTechnique = MapEffect.Techniques["Selection"];
        _mapRenderer.SetRenderTarget(DebugDrawSelectionBuffer ? null : _selectionBuffer);
        _mapRenderer.Begin
        (
            MapEffect,
            RasterizerState.CullNone,
            SamplerState.PointClamp,
            _DepthStencilState,
            BlendState.AlphaBlend
        );
        foreach (var (x,y) in ViewRange.Iterate())
        {
            var landTile = LandTiles[x, y];
            if (landTile != null)
            {
                DrawLand(landTile, landTile.ObjectIdColor);
            }

            var tiles = StaticsManager.Get(x, y);
            if(tiles == null) continue;
            foreach (var tile in tiles)
            {
                if (tile.CanDraw)
                {
                    DrawStatic(tile, tile.ObjectIdColor);
                }
            }
        }
        _mapRenderer.End();
    }
    
    private void DrawLights(Camera camera)
    {
        if (App.Lights.MaxGlobalLight && !App.Lights.AltLights.Value && !DebugDrawLightMap) 
        {
            return; //Little performance boost
        }
        MapEffect.WorldViewProj = camera.FnaWorldViewProj;
        MapEffect.CurrentTechnique = MapEffect.Techniques["Statics"];
        _mapRenderer.SetRenderTarget(DebugDrawLightMap ? null : _lightMap);
        _gfxDevice.Clear(ClearOptions.Target, App.Lights.GlobalLightLevelColor, 0f, 0);
        _mapRenderer.Begin
        (
            MapEffect,
            RasterizerState.CullNone, 
            SamplerState.PointClamp,
            DepthStencilState.None, 
            BlendState.Additive
        );
        foreach (var kvp in StaticsManager.LightTiles)
        {
            var staticTile = kvp.Key;
            var light = kvp.Value;
            if (light.CanDraw)
            {
                if (CanDrawStatic(staticTile))
                {
                    _mapRenderer.DrawMapObject(light, default);
                }
            }
        }
        _mapRenderer.End();
    }

    private void DrawLand(Camera camera, RectU16 viewRange, string technique = "Terrain")
    {
        if (!ShowLand.Value)
        {
            return;
        }
        MapEffect.WorldViewProj = camera.FnaWorldViewProj;
        MapEffect.CurrentTechnique = MapEffect.Techniques[technique];
        _mapRenderer.Begin
        (
            MapEffect,
            RasterizerState.CullNone,
            SamplerState.PointClamp,
            _DepthStencilState,
            BlendState.AlphaBlend
        );
           
        var history = App.UIManager.GetWindow<HistoryWindow>();
        foreach (var (x,y) in viewRange.Iterate())
        {
            var tile = LandTiles[x, y];
            if (tile != null && tile.CanDraw)
            {
                var hueOverride = Vector4.Zero;
                if (WalkableSurfaces.Value && !GetLandData(tile.LandTile.Id).IsWet && !IsIgnoredLand(tile.LandTile.Id))
                {
                    hueOverride = IsWalkable(tile) ? WalkableHue : NonWalkableHue;

                }
                else if (technique == "Terrain" && history.IsHighlighted(tile))
                {
                    hueOverride = HistoryHue;
                }
                DrawLand(tile, hueOverride);
            }
        }
        
        foreach (var tile in GhostLandTiles.Values)
        {
            DrawLand(tile, GhostLandTilesHue);
        }
        _mapRenderer.End();
    }

    private void DrawLandHeight()
    {
        if (!FlatView.Value || !FlatShowHeight.Value)
        {
            return;
        }
        var font = _fontSystem.GetFont(18 * Camera.Zoom);
        var halfTile = TILE_SIZE * 0.5f * Camera.Zoom;
        _spriteBatch.Begin();
        foreach (var (x, y) in ViewRange.Iterate())
        {
            var tile = LandTiles[x, y];
            if (tile != null && tile.CanDraw)
            {
                DrawTileHeight(tile, font, halfTile);
            }
        }
        foreach (var tile in GhostLandTiles.Values)
        {
            DrawTileHeight(tile, font, halfTile);
        }
        _spriteBatch.End();
    }

    private void DrawTileHeight(LandObject tile, DynamicSpriteFont font, float yOffset)
    {
        var text = tile.LandTile.Z.ToString();
        var halfTextSize = font.MeasureString(text) / 2;
        var tilePos = tile.Vertices[0].Position;
        var projected = _gfxDevice.Viewport.Project
            (new FNAVector3(tilePos.X, tilePos.Y, tilePos.Z), Camera.FnaWorldViewProj, Matrix.Identity, Matrix.Identity);
        var pos = new Vector2
            (projected.X - halfTextSize.X, projected.Y + yOffset);
        var windowRect = _gameWindow.ClientBounds;
        if (pos.X > 0 && pos.X < windowRect.Width && pos.Y > 0 &&
            pos.Y < windowRect.Height)
        {
            _spriteBatch.DrawString(font, text, new FNAVector2(pos.X, pos.Y), FNAColor.White);
        }
    }

    private void DrawStatics(Camera camera, RectU16 viewRange)
    {
        if (!ShowStatics.Value)
        {
            return;
        }
        MapEffect.WorldViewProj = camera.FnaWorldViewProj;
        MapEffect.CurrentTechnique = MapEffect.Techniques["Statics"];
        _mapRenderer.Begin
        (
            MapEffect,
            RasterizerState.CullNone,
            SamplerState.PointClamp,
            _DepthStencilState,
            BlendState.AlphaBlend
        );
        var history = App.UIManager.GetWindow<HistoryWindow>();
        foreach (var (x,y) in viewRange.Iterate())
        {
            var tiles = StaticsManager.Get(x, y);
            if(tiles == null) continue;
            foreach (var tile in tiles)
            {
                if (tile.CanDraw)
                {
                    var hueOverride = Vector4.Zero;
                    if (WalkableSurfaces.Value && GetStaticData(tile.Tile.Id).IsSurface)
                    {
                        hueOverride = IsWalkable(tile) ? WalkableHue : NonWalkableHue;
                    }
                    else if (history.IsHighlighted(tile))
                    {
                        hueOverride = HistoryHue;
                    }
                    DrawStatic(tile, hueOverride);
                }
            }
        }
        foreach (var tile in StaticsManager.GhostTiles)
        {
            DrawStatic(tile);
        }
        _mapRenderer.End();
    }

    public void ApplyLights()
    {
        if (App.Lights.MaxGlobalLight && !App.Lights.AltLights.Value) 
        {
            return; //Skip lighting
        }
        _spriteBatch.Begin(SpriteSortMode.Deferred, App.Lights.ApplyBlendState);
        _spriteBatch.Draw(_lightMap, FNAVector2.Zero, App.Lights.ApplyBlendColor);
        _spriteBatch.End();
    }

    public void DrawVirtualLayer()
    {
        if (!ShowVirtualLayer)
        {
            return;
        }
        MapEffect.CurrentTechnique = MapEffect.Techniques["VirtualLayer"];
        _mapRenderer.Begin
        (
            MapEffect,
            RasterizerState.CullNone,
            SamplerState.PointClamp,
            _DepthStencilState,
            BlendState.AlphaBlend
        );
        VirtualLayer.Z = (short)VirtualLayerZ;
        _mapRenderer.DrawMapObject(VirtualLayer, Vector4.Zero);
        _mapRenderer.End();
    }

    public void DrawImageOverlay(bool aboveTerrain)
    {
        if (!ImageOverlay.Enabled.Value || ImageOverlay.Texture == null)
        {
            return;
        }
        if (ImageOverlay.DrawAboveTerrain.Value != aboveTerrain)
        {
            return;
        }
        MapEffect.WorldViewProj = Camera.FnaWorldViewProj;
        MapEffect.CurrentTechnique = MapEffect.Techniques["ImageOverlay"];
        _mapRenderer.Begin
        (
            MapEffect,
            RasterizerState.CullNone,
            SamplerState.LinearClamp,
            DepthStencilState.None,
            BlendState.AlphaBlend
        );
        _mapRenderer.DrawMapObject(ImageOverlay, Vector4.Zero);
        _mapRenderer.End();
    }

    public bool Export = false;
    public string ExportPath = "render.png";
    public int ExportWidth = 1920;
    public int ExportHeight = 1080;
    public float ExportZoom = 1.0f;
    
    public void ExportImage()
    {
        var pp = _gfxDevice.PresentationParameters;
        if (ExportWidth != pp.BackBufferWidth || ExportHeight != pp.BackBufferHeight)
        {
            pp.BackBufferWidth = ExportWidth;
            pp.BackBufferHeight = ExportHeight;
            pp.DeviceWindowHandle = App.Window.Handle;
            _gfxDevice.Reset(pp);
        }
        var myRenderTarget = new RenderTarget2D(_gfxDevice, ExportWidth, ExportHeight, false, SurfaceFormat.Color, DepthFormat.Depth24);
        var newLightMap = new RenderTarget2D
        (
            _gfxDevice,
            ExportWidth,
            ExportHeight,
            _lightMap.LevelCount >  1,
            _lightMap.Format,
            _lightMap.DepthStencilFormat
        );
        _lightMap.Dispose();
        _lightMap = newLightMap;
        
        var myCamera = new Camera();
        myCamera.Position = Camera.Position;
        myCamera.Zoom = ExportZoom;
        var rbounds = myRenderTarget.Bounds;
        myCamera.ScreenSize = new Rectangle(rbounds.X, rbounds.Y, rbounds.Width, rbounds.Height);
        myCamera.Update();
        
        var cameraBounds = CalculateViewRange(myCamera);
        Client.RequestBlocks(cameraBounds);
        while(Client.WaitingForBlocks) 
            Client.Update();
        
        foreach (var landObject in _ToRecalculate)
        {
            landObject.Update();
        }
        _ToRecalculate.Clear();
        
        MapEffect.WorldViewProj = myCamera.FnaWorldViewProj;
        DrawLights(myCamera);
        _mapRenderer.SetRenderTarget(myRenderTarget, new FNARectangle(0,0, ExportWidth, ExportHeight));
        DrawLand(myCamera, cameraBounds);
        DrawStatics(myCamera, cameraBounds);
        ApplyLights();
        using var fs = new FileStream(ExportPath, FileMode.OpenOrCreate);
        if(ExportPath.EndsWith(".png"))
            myRenderTarget.SaveAsPng(fs, myRenderTarget.Width, myRenderTarget.Height);
        else
        {
            if (!ExportPath.EndsWith(".jpg"))
            {
                Console.WriteLine("[EXPORT], invalid file format, exporting as JPEG");
            }
            myRenderTarget.SaveAsJpeg(fs, myRenderTarget.Width, myRenderTarget.Height);
        }
        _mapRenderer.SetRenderTarget(null);
        myRenderTarget.Dispose();
        OnWindowsResized(_gameWindow);
    }

    public void OnWindowsResized(GameWindow window)
    {
        var windowSize = window.ClientBounds;
        Camera.ScreenSize = new Rectangle(windowSize.X, windowSize.Y, windowSize.Width, windowSize.Height);
        Camera.Update();

        _selectionBuffer?.Dispose();
        _selectionBuffer = new RenderTarget2D
        (
            _gfxDevice,
            windowSize.Width,
            windowSize.Height,
            false,
            SurfaceFormat.Color,
            DepthFormat.Depth24
        );
        _lightMap?.Dispose();
        _lightMap = new RenderTarget2D
        (
            _gfxDevice,
            windowSize.Width,
            windowSize.Height,
            
            false,
            SurfaceFormat.Color,
            DepthFormat.None
        );
    }
}
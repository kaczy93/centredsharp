using CentrED.IO;
using CentrED.Map;
using CentrED.Renderer;
using CentrED.Tools;
using CentrED.UI.Windows;
using CentrED.Utils;
using Hexa.NET.ImGui;
using Hexa.NET.ImGui.Backends.SDL3;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using static SDL3.SDL;
using static CentrED.CentrED;
using static CentrED.LangEntry;
using Rectangle = System.Drawing.Rectangle;
using Vector2 = System.Numerics.Vector2;
using FNARectangle = Microsoft.Xna.Framework.Rectangle;

namespace CentrED.UI;

public class UIManager
{
    public enum Category
    {
        Menu, 
        Main,
        Tools,
    }

    internal UIRenderer _uiRenderer;
    private GraphicsDevice _graphicsDevice;
    
    // Event handling
    private SDL_EventFilter _EventFilter;
    private SDL_EventFilter _PrevEventFilter;

    public const string LAYOUT_EXT = ".imgui.ini";
    private const string DEFAULT_LAYOUT = "imgui.ini.default";

    public readonly bool HasViewports;

    private readonly WorkspaceMenu _workspaceMenu = new();
    private Dictionary<Type, Window> _AllWindows = new();
    public IReadOnlyDictionary<Type, Window> AllWindows => _AllWindows.AsReadOnly();
    private List<Window> MainWindows = [];
    private List<Window> ToolsWindows = [];
    private List<Window> MenuWindows = [];

    internal DebugWindow DebugWindow;
    public bool ShowTestWindow;
    public ConfigValue<bool> Viewports = App.Config.Init("ui.viewports", false);
    private ImFontPtr[] _Fonts;
    private int _FontIndex;
    public string[] FontNames { get; }
    public ConfigValue<string> FontName = App.Config.Init("ui.font_name", "ProggyClean.ttf");
    public ConfigValue<int> FontSizeConf = App.Config.Init("ui.font_size", 13);
    public ConfigValue<NumberDisplayFormat> NumberFormat = App.Config.Init("ui.number_display_format", NumberDisplayFormat.HEX);
    public ConfigValue<string> ThemeConf = App.Config.Init("ui.theme", Themes.DARK);
    public event Action? FontChanged;

    public void OnFontChanged()
    {
        FontChanged?.Invoke();
    }

    public int FontSize
    {
        get => FontSizeConf.Value;
        set
        {
            FontSizeConf.Value = value;
            ImGui.PopFont();
            ImGui.PushFont(_Fonts[_FontIndex], value);
            OnFontChanged();
        }
    }

    public int FontIndex
    {
        get => _FontIndex;
        set
        {
            _FontIndex = value;
            FontName.Value = FontNames[_FontIndex];
            ImGui.PopFont();
            ImGui.PushFont(_Fonts[_FontIndex], FontSizeConf.Value);
            OnFontChanged();
        }
    }

    public string Theme
    {
        get => ThemeConf.Value;
        set
        {
            ThemeConf.Value = value;
            Themes.Apply(value);
        }
    }

    public unsafe UIManager(GraphicsDevice gd, GameWindow window)
    {
        _graphicsDevice = gd;

        var context = ImGui.CreateContext();
        ImGui.SetCurrentContext(context);
        ImGuiImplSDL3.SetCurrentContext(context);
        Themes.Apply(Theme);
        var io = ImGui.GetIO();

        var glContext = SDL_GL_GetCurrentContext();
        if (glContext == IntPtr.Zero) 
        {
            ImGuiImplSDL3.InitForSDLGPU((SDLWindow*)window.Handle);
            //Viewports work for non-OpenGL
            io.BackendFlags |= ImGuiBackendFlags.RendererHasViewports;
        }
        else
        {
            ImGuiImplSDL3.InitForOpenGL((SDLWindow*)window.Handle, (void*)glContext);
        }
        io.BackendFlags |= ImGuiBackendFlags.RendererHasVtxOffset;
        io.BackendFlags |= ImGuiBackendFlags.RendererHasTextures;
        
        HasViewports = io.BackendFlags.HasFlag(ImGuiBackendFlags.RendererHasViewports) && io.BackendFlags.HasFlag(ImGuiBackendFlags.PlatformHasViewports);

        io.ConfigFlags |= ImGuiConfigFlags.DockingEnable;
        if(Viewports.Value)
            io.ConfigFlags |= ImGuiConfigFlags.ViewportsEnable;
        io.ConfigInputTrickleEventQueue = false;
        
        io.IniFilename = null;
        LoadLayout();
        App.Workspace.Saving += SaveLayout;
        App.Workspace.Changed += () => _loadLayout = true;

        _uiRenderer = new UIRenderer(_graphicsDevice, HasViewports);
        
        AddWindow(Category.Main, new ConnectWindow());
        AddWindow(Category.Main, new ServerWindow());
        AddWindow(Category.Main, new OptionsWindow());
        AddWindow(Category.Main, new ExportWindow());

        AddWindow(Category.Tools, new InfoWindow());
        AddWindow(Category.Tools, new ToolboxWindow());
        AddWindow(Category.Tools, new FilterWindow());
        AddWindow(Category.Tools, new TilesWindow());
        AddWindow(Category.Tools, new HuesWindow());
        AddWindow(Category.Tools, new BlueprintsWindow());
        AddWindow(Category.Tools, new LandBrushManagerWindow());
        AddWindow(Category.Tools, new LSOWindow());
        AddWindow(Category.Tools, new ChatWindow());
        AddWindow(Category.Tools, new HistoryWindow());
        AddWindow(Category.Tools, new ServerAdminWindow());
        AddWindow(Category.Tools, new ImageOverlayWindow());

        AddWindow(Category.Menu, new MinimapWindow());
        DebugWindow = new DebugWindow();
        
        // Use a filter to get SDL events for your extra window
        IntPtr prevUserData;
        SDL_GetEventFilter(
            out _PrevEventFilter,
            out prevUserData
        );
        _EventFilter = EventFilter;
        SDL_SetEventFilter(
            _EventFilter,
            prevUserData
        );
        
        LoadFonts();
        FontNames = _Fonts.Select(x => x.GetDebugNameS()).ToArray();
        var fontIndex = Array.IndexOf(FontNames, FontName.Value);
        if (fontIndex != -1)
        {
            _FontIndex = fontIndex;
        }
    }
    
    private unsafe bool EventFilter(IntPtr userdata, SDL_Event* evt)
    {
        ImGuiImplSDL3.ProcessEvent((SDLEvent*)evt);
        if (_PrevEventFilter != null)
        {
            return _PrevEventFilter(userdata, evt);
        }
        return true;
    }

    private unsafe void LoadFonts()
    {
        var io = ImGui.GetIO();
        var fontFiles = Directory.GetFiles(".", "*.ttf");
        _Fonts = new ImFontPtr[fontFiles.Length + 1];
        _Fonts[0] = io.Fonts.AddFontDefault();
        var fontIndex = 1;
        foreach (var fontFile in fontFiles)
        {
            _Fonts[fontIndex] = io.Fonts.AddFontFromFileTTF(fontFile);
            fontIndex++;
        }
    }

    public void AddWindow(Category category, Window window)
    {
        _AllWindows.Add(window.GetType(), window);
        switch (category)
        {
            case Category.Main: 
                MainWindows.Add(window);
                break;
            case Category.Tools:
                ToolsWindows.Add(window);
                break;
            case Category.Menu:
                MenuWindows.Add(window); 
                break;
        }
    }
    
    public bool CapturingMouse => ImGui.GetIO().WantCaptureMouse;
    public bool CapturingKeyboard => ImGui.GetIO().WantCaptureKeyboard;
    
    private bool openContextMenu;
    private TileObject? contextMenuTile;

    public Vector2 MaxWindowSize()
    {
        int x = 0;
        int y = 0;
        var platformIO = ImGui.GetPlatformIO();
        for (int i = 0; i < platformIO.Viewports.Size; i++)
        {
            ImGuiViewportPtr vp = platformIO.Viewports[i];
            x = Math.Max(x, (int)vp.Size.X);
            y = Math.Max(y, (int)vp.Size.Y);
        }
        return new Vector2(x, y);
    }

    public void NewFrame()
    {
        if(ImGui.GetMainViewport().PlatformRequestClose)
            App.Exit();
        Metrics.Start("NewFrameUI");
        ImGuiImplSDL3.NewFrame();
        Metrics.Stop("NewFrameUI");
        _windowRects.Clear();
    }

    private List<Rectangle> _windowRects = [];
    public void AddCurrentWindowRect()
    {
        var pos = ImGui.GetWindowPos() - ImGui.GetMainViewport().Pos;
        var size =  ImGui.GetWindowSize();
        _windowRects.Add(new Rectangle((int)pos.X, (int)pos.Y, (int)size.X, (int)size.Y));
    }

    public bool IsOverUI(int x, int y)
    {
        foreach (var rect in _windowRects)
        {
            if (rect.Contains(x, y))
                return true;
        }
        return false;
    }
    

    public void Draw()
    {
        NewFrame();
        Metrics.Start("DrawUI");
        if (_loadLayout)
            LoadLayout();
        if (ImGui.GetIO().WantSaveIniSettings)
            SaveLayout();
        ImGui.NewFrame();
        DrawUI();
        ImGui.Render();
        _uiRenderer.RenderMainWindow();
        Metrics.Stop("DrawUI");
    }

    public void DrawExtraWindows()
    {
        if (ImGui.GetIO().ConfigFlags.HasFlag(ImGuiConfigFlags.ViewportsEnable))
        {
            Metrics.Start("DrawUIWindows");
            ImGui.UpdatePlatformWindows();
            ImGui.RenderPlatformWindowsDefault();
            Metrics.Stop("DrawUIWindows");
        }
    }

    public void OpenContextMenu(TileObject? selected)
    {
        openContextMenu = true;
        contextMenuTile = selected;
    }

    private bool _resetLayout;
    private bool _loadLayout;

    private string LayoutPath => App.Workspace.PathOf(App.Workspace.ActiveName.Value, LAYOUT_EXT);

    private void LoadLayout()
    {
        _loadLayout = false;
        var path = File.Exists(LayoutPath) ? LayoutPath : DEFAULT_LAYOUT;
        if (File.Exists(path))
            ImGui.LoadIniSettingsFromDisk(path);
    }

    private void SaveLayout()
    {
        ImGui.SaveIniSettingsToDisk(LayoutPath);
        ImGui.GetIO().WantSaveIniSettings = false;
    }

    protected virtual void DrawUI()
    {
        ShowCrashInfo();
        if (App.Closing)
            return;
        ImGui.PushFont(_Fonts[_FontIndex], FontSize);
        ServerStatePopup();
        
        if (_resetLayout)
        {
            ImGui.LoadIniSettingsFromDisk(DEFAULT_LAYOUT);
            ImGuiP.MarkIniSettingsDirty();
            foreach (var window in AllWindows.Values)
            {
                window.IsOpen.Reset();
            }
            _resetLayout = false;
        }
        ImGui.DockSpaceOverViewport(ImGuiDockNodeFlags.PassthruCentralNode | ImGuiDockNodeFlags.NoDockingOverCentralNode);
        DrawContextMenu();
        DrawMainMenu();
        DrawStatusBar();
        foreach (var window in _AllWindows.Values)
        { 
            window.Draw();   
        }
        DebugWindow.Draw();
        if (ShowTestWindow)
        {
            ImGui.SetNextWindowPos(new Vector2(650, 20), ImGuiCond.FirstUseEver);
            ImGui.ShowDemoWindow(ref ShowTestWindow);
        }
        ImGui.PopFont();
    }
    
    private void DrawContextMenu()
    {
        var selected = contextMenuTile;
        if (openContextMenu)
        {
            if(selected != null)
                ImGui.OpenPopup("MainPopup");
            openContextMenu = false;
        }
        if (ImGui.BeginPopup("MainPopup"))
        {
            var close = false;
            if (selected != null)
            {
                if (ImGui.Button(App.Lang.Get(GRAB_TILE)))
                {
                    GetWindow<TilesWindow>().UpdateSelection(selected);
                    close = true;
                }
                if (ImGui.Button(App.Lang.Get(GRAB_Z)))
                {
                    App.MapManager.ActiveTool.GrabZ(selected.Tile.Z);
                    close = true;
                }
                if (selected is StaticObject so)
                {
                    if (ImGui.Button(App.Lang.Get(GRAB_HUE)))
                    {
                        GetWindow<HuesWindow>().UpdateSelection(so);
                        close = true;
                    }
                    if (ImGui.Button(App.Lang.Get(FILTER_TILE)))
                    {
                        if (!App.MapManager.ObjectIdFilter.Value.Add(so.Tile.Id))
                            App.MapManager.ObjectIdFilter.Value.Remove(so.Tile.Id);
                        close = true;
                    }
                }
            }
            if(close)
            {
                contextMenuTile = null;
                ImGui.CloseCurrentPopup();
            }
            ImGui.EndPopup();
        }
    }

    private void DrawMainMenu()
    {
        if (ImGui.BeginMainMenuBar())
        {
            if (ImGui.BeginMenu("CentrED"))
            {
                MainWindows.ForEach(w => w.DrawMenuItem());
                ImGui.Separator();
                if (ImGui.MenuItem(App.Lang.Get(QUIT)))
                    App.Exit();
                ImGui.EndMenu();
            }
            if (ImGui.BeginMenu(App.Lang.Get(EDIT)))
            {
                if (ImGui.MenuItem(App.Lang.Get(UNDO), "Ctrl+Z", false, App.Client.CanUndo))
                {
                    App.Client.Undo();
                }
                if (ImGui.MenuItem(App.Lang.Get(REDO), "Ctrl+Shift+Z", false, App.Client.CanRedo))
                {
                    App.Client.Redo();
                }
                ImGui.EndMenu();
            }
            if (ImGui.BeginMenu(App.Lang.Get(VIEW)))
            {
                if (ImGui.MenuItem(App.Lang.Get(RESET_ZOOM), "ESC"))
                {
                    App.MapManager.Camera.ResetCamera();
                }
                ImGui.MenuItem(App.Lang.Get(WALKABLE_SURFACES), "Ctrl + W", ref App.MapManager.WalkableSurfaces.Value);
                if (ImGui.BeginMenu(App.Lang.Get(FLAT_VIEW)))
                {
                    if (ImGui.MenuItem(App.Lang.Get(ENABLED), "Ctrl + F", ref App.MapManager.FlatView.Value))
                    {
                        App.MapManager.UpdateAllTiles();
                    }
                    ImGui.MenuItem(App.Lang.Get(SHOW_HEIGHT), "Ctrl + H", ref App.MapManager.FlatShowHeight.Value);
                    ImGui.EndMenu();
                }
                ImGui.MenuItem(App.Lang.Get(ANIMATE_OBJECTS), App.Keymap.ToggleAnimatedStatics.Shortcut, ref App.MapManager.AnimatedStatics.Value);
                ImGui.MenuItem(App.Lang.Get(TERRAIN_GRID), "Ctrl + G", ref App.MapManager.ShowGrid.Value);
                ImGui.MenuItem(App.Lang.Get(NODRAW_TILES), "", ref App.MapManager.ShowNoDraw.Value);
                ImGui.EndMenu();
            }
            if (ImGui.BeginMenu(App.Lang.Get(TOOLS)))
            {
                ToolsWindows.ForEach(w => w.DrawMenuItem());
                ImGui.EndMenu();
            }
            
            MenuWindows.ForEach(w => w.DrawMenuItem());
            if (ImGui.BeginMenu(App.Lang.Get(HELP)))
            {
                if (ImGui.MenuItem(App.Lang.Get(RESET_LAYOUT), false, File.Exists(DEFAULT_LAYOUT)))
                {
                    _resetLayout = true;
                }
                if (ImGui.MenuItem(App.Lang.Get(CLEAR_CACHE), "CTRL+R"))
                {
                    App.MapManager.Reset();
                }
                //Credits
                //About
                ImGui.Separator();
                DebugWindow.DrawMenuItem();
                ImGui.EndMenu();
            }

            // Add a spacer item, then continue on the same line.
            // This works reliably in a MainMenuBar.
            ImGui.Dummy(new Vector2(50f, 0f));
            ImGui.SameLine(0f, 0f);
            _workspaceMenu.DrawTopBarEntry();
            App.UIManager.AddCurrentWindowRect();
            ImGui.EndMainMenuBar();

            // Draw workspace popups/toasts outside the menu-bar scope so they render on top.
            _workspaceMenu.DrawPopups();
        }
    }

    private void DrawStatusBar()
    {
        if (ImGuiEx.BeginStatusBar())
        {
            var connectWindow = App.UIManager.GetWindow<ConnectWindow>();
            ImGui.TextColored(Themes.Readable(connectWindow.InfoColor), ImGuiEx.EscapeFormat(connectWindow.Info));
            if(App.Client.Running)
            {
                ImGui.SameLine();
                ImGui.TextUnformatted($"{App.Profile.ActiveName.Value} ({App.Client.AccessLevel})");
                ImGui.SameLine();
                ImGui.TextDisabled("|");
                ImGui.SameLine();
                var mapManager = App.MapManager;
                if (mapManager.Selected != null)
                {
                    string tileDisplay = mapManager.Selected switch
                    {
                        LandObject land => $"Land {land.Tile.Id.FormatId()} <{land.Tile.X},{land.Tile.Y},{land.Tile.Z}>",
                        StaticObject stat => $"Object {stat.Tile.Id.FormatId()} <{stat.Tile.X},{stat.Tile.Y},{stat.Tile.Z}> Hue:{((StaticTile)stat.Tile).Hue.FormatId()}",
                        _ => mapManager.Selected.Tile?.ToString() ?? "Unknown"
                    };
                    ImGui.TextUnformatted(tileDisplay);
                }
                ImGui.SameLine();
                if (mapManager.ActiveTool is BaseTool bt && bt.AreaMode)
                {
                    ImGui.Text($"Area: {bt.Area.Width}x{bt.Area.Height}");
                    ImGui.SameLine();
                }
                if (mapManager.ActiveTool is LandBrushTool landBrushTool && landBrushTool.ContourStatus.Length > 0)
                {
                    landBrushTool.DrawContourStatus();
                    ImGui.SameLine();
                }
                var rightAligned = $"X: {mapManager.TilePosition.X} Y: {mapManager.TilePosition.Y} Zoom: {mapManager.Camera.Zoom:F1} | FPS: {ImGui.GetIO().Framerate:F1}";
                ImGui.SetCursorPosX(ImGui.GetWindowWidth() - ImGui.CalcTextSize(rightAligned).X - ImGui.GetStyle().WindowPadding.X);
                ImGui.Text(rightAligned);
                App.UIManager.AddCurrentWindowRect();
            }
            ImGuiEx.EndStatusBar();
        }
    }

    internal bool DrawImage(Texture2D? tex, FNARectangle bounds)
    {
        return DrawImage(tex, new Rectangle(bounds.X, bounds.Y, bounds.Width, bounds.Height), new Vector2(bounds.Width, bounds.Height));
    }
    
    internal bool DrawImage(Texture2D? tex, FNARectangle bounds, Vector2 size, bool stretch = false)
    {
        return DrawImage(tex,  new Rectangle(bounds.X, bounds.Y, bounds.Width, bounds.Height), size, stretch);
    }

    
    internal bool DrawImage(Texture2D? tex, Rectangle bounds)
    {
        return DrawImage(tex, bounds, new Vector2(bounds.Width, bounds.Height));
    }
    
    internal unsafe bool DrawImage(Texture2D? tex, Rectangle bounds, Vector2 size, bool stretch = false)
    {
        if (tex == null)
        {
            ImGui.Dummy(size);
            return false;
        }
        var texPtr = _uiRenderer.BindTexture(tex);
        var oldPos = ImGui.GetCursorPos();
        var offsetX = (size.X - bounds.Width) / 2;
        var offsetY = (size.Y - bounds.Height) / 2;
        if (!stretch)
        {
            ImGui.Dummy(size);
            ImGui.SetCursorPosX(oldPos.X + Math.Max(0, offsetX));
            ImGui.SetCursorPosY(oldPos.Y + Math.Max(0, offsetY));
        }
        var fWidth = (float)tex.Width;
        var fHeight = (float)tex.Height;
        var targetSize = stretch ? size : new Vector2(Math.Min(bounds.Width, size.X), Math.Min(bounds.Height, size.Y));
        var uvOffsetX = stretch ? 0 : Math.Min(0, offsetX);
        var uvOffsetY = stretch ? 0 : Math.Min(0, offsetY);
        var uv0 = new Vector2((bounds.X - uvOffsetX) / fWidth, (bounds.Y - uvOffsetY) / fHeight);
        var uv1 = new Vector2((bounds.X + bounds.Width + uvOffsetX) / fWidth, (bounds.Y + bounds.Height + uvOffsetY) / fHeight);
        ImGui.Image(new ImTextureRef(null, texPtr), targetSize, uv0, uv1);
        return true;
    }

    private bool _showCrashPopup;
    private string _crashText = "";

    public void ReportCrash(Exception exception)
    {
        _showCrashPopup = true;
        _crashText = exception.ToString();
        App.Closing = true;
    }

    public void ShowCrashInfo()
    {
        if (App.Closing)
        {
            ImGui.Begin("Crash");
            ImGui.OpenPopup("CrashWindow");
            if (ImGui.BeginPopupModal
                (
                    "CrashWindow",
                    ref _showCrashPopup,
                    ImGuiWindowFlags.AlwaysAutoResize | ImGuiWindowFlags.NoTitleBar
                ))
            {
                ImGui.Text(App.Lang.Get(APP_CRASHED));
                ImGui.InputTextMultiline
                    (" ", ref _crashText, 1000, new Vector2(800, 150), ImGuiInputTextFlags.ReadOnly);
                if (ImGui.Button(App.Lang.Get(COPY_TO_CLIPBOARD)))
                {
                    ImGui.SetClipboardText(_crashText);
                }
                ImGui.Separator();
                if (ImGui.Button(App.Lang.Get(QUIT)))
                {
                    File.WriteAllText("Crash.log", _crashText);
                    App.Exit();
                }
                ImGui.EndPopup();
            }
            ImGui.End();
        }
    }

    private bool _showServerStatePopup;
    public void ServerStatePopup()
    {
        if (!App.Client.Running)
        {
            _showServerStatePopup = false;
            return;
        }
        if (App.Client.ServerState != ServerState.Running)
        {
            ImGui.OpenPopup("ServerState");
            _showServerStatePopup = true;
        }
        if (ImGui.BeginPopupModal
            (
                "ServerState",
                ref _showServerStatePopup,
        ImGuiWindowFlags.AlwaysAutoResize | ImGuiWindowFlags.NoTitleBar
            ))
        {
            ImGui.Text(App.Lang.Get(SERVER_IS_PERFORMING_OPERATION));
            ImGui.Text($"{App.Lang.Get(STATE)}: {App.Client.ServerState.ToString()}");
            ImGui.TextUnformatted($"{App.Lang.Get(REASON)}: {App.Client.ServerStateReason}");
            if (App.Client.ServerState == ServerState.Running)
            {
                ImGui.CloseCurrentPopup();
            }
            ImGui.EndPopup();
        }
    }
    
    public T GetWindow<T>() where T : Window
    {
        return (T)_AllWindows[typeof(T)];
    }
}

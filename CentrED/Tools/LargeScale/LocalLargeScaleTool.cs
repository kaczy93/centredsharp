using CentrED.Client;
using CentrED.Network;
using CentrED.UI;
using Hexa.NET.ImGui;
using static CentrED.CentrED;
using static CentrED.LangEntry;

namespace CentrED.Tools;

public abstract class LocalLargeScaleTool : LargeScaleTool
{
    private static CentrEDClient _secondaryClient = new();
    private static bool _secondaryClientConnectionTest;
    private static string _secondaryClientConnectionTestStatus = "";
    private static string _secondaryClientUsername = "";
    private static string _secondaryClientPassword = "";
    private static bool _useMainClient;

    private static Task? _submitTask;
    protected static string _submitStatus = "";
    public override string SubmitStatus => _submitStatus;

    public override bool IsRunning => _submitTask is { IsCompleted: false };

    public override void OnSelected()
    {
        _submitStatus = "";
    }

    public override bool DrawUI()
    {
        ImGui.Checkbox(App.Lang.Get(USE_MAIN_CLIENT), ref _useMainClient);
        if (_useMainClient)
        {
            ImGui.Text(App.Lang.Get(USE_MAIN_CLIENT_TOOLTIP1));
            ImGui.Text(App.Lang.Get(USE_MAIN_CLIENT_TOOLTIP2));
        }
        else
        {
            ImGui.PushItemWidth(160);
            ImGui.Text(App.Lang.Get(SECONDARY_CREDENTIALS));
            ImGui.SameLine();
            ImGui.TextDisabled("(?)"u8);
            ImGui.InputText(App.Lang.Get(USERNAME), ref _secondaryClientUsername, 64);
            ImGui.InputText(App.Lang.Get(PASSWORD), ref _secondaryClientPassword, 64, ImGuiInputTextFlags.Password);
            ImGui.PopItemWidth();
            if (ImGui.Button(App.Lang.Get(TEST_CONNECTION)))
            {
                try
                {
                    _secondaryClient.Connect
                        (App.Client.Hostname, App.Client.Port, _secondaryClientUsername, _secondaryClientPassword);
                    _secondaryClientConnectionTest = _secondaryClient.Running;
                    _secondaryClientConnectionTestStatus = _secondaryClient.Status;
                    _secondaryClient.Disconnect();
                }
                catch (Exception e)
                {
                    Console.WriteLine(e);
                }
            }
            ImGui.SameLine();
            if (_secondaryClient.Hostname != "")
            {
                ImGui.TextColored(Themes.Readable(_secondaryClientConnectionTest ? ImGuiColor.Green : ImGuiColor.Red), ImGuiEx.EscapeFormat(_secondaryClientConnectionTestStatus));
            }
        }
        ImGui.Separator();
        return DrawToolUI();
    }

    protected abstract bool DrawToolUI();

    public sealed override void Submit(RectU16 area)
    {
        if (_useMainClient)
        {
            try
            {
                App.MapManager.DisableBlockLoading();
                PreProcessArea(App.Client, area);
                ProcessArea(App.Client, area);
                PostProcessArea(App.Client, area);
                App.MapManager.EnableBlockLoading();
                _submitStatus = App.Lang.Get(DONE);
            }
            catch (Exception)
            {
                _submitStatus = App.Lang.Get(FAILED);
            }
        }
        else
        {
            _submitTask = Task.Run
            (() =>
                {
                    try
                    {
                        _secondaryClient.Connect
                            (App.Client.Hostname, App.Client.Port, _secondaryClientUsername, _secondaryClientPassword);
                        PreProcessArea(_secondaryClient, area);
                        ProcessArea(_secondaryClient, area);
                        PostProcessArea(_secondaryClient, area);
                        _secondaryClient.Disconnect();
                        _submitStatus = App.Lang.Get(DONE);
                    }
                    catch (Exception)
                    {
                        _submitStatus = App.Lang.Get(FAILED);
                    }
                }
            );
        }
    }

    protected virtual void PreProcessArea(CentrEDClient client, RectU16 area)
    {
        client.LoadBlocks(area);
    }

    private void ProcessArea(CentrEDClient client, RectU16 area)
    {
        double totalTiles = area.Width * area.Height;
        var processedTiles = 0;
        foreach (var (x,y) in new TileRange(area))
        {
            ProcessTile(client, x, y);
            processedTiles++;
            if (processedTiles % 10 == 0)
            {
                var progress = processedTiles / totalTiles * 100;
                _submitStatus = $"{progress:F0}%";
                client.Update();
            }
        }
    }

    protected abstract void ProcessTile(CentrEDClient client, ushort x, ushort y);

    protected virtual void PostProcessArea(CentrEDClient client, RectU16 area)
    {
        
    }
}
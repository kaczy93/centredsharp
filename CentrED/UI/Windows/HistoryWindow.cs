using System.Numerics;
using CentrED.Client;
using CentrED.Map;
using CentrED.Network;
using CentrED.Utils;
using Hexa.NET.ImGui;
using static CentrED.CentrED;
using static CentrED.LangEntry;

namespace CentrED.UI.Windows;

public class HistoryWindow : Window
{
    public override string Name => App.Lang.Get(HISTORY_WINDOW) + "###History";

    private const int MAX_OPERATIONS = 100;
    private const int MAX_DETAILS = 200;

    // Selected operation: the tiles it changed are highlighted on the map
    private Packet[]? _selected;
    // Positions where the land changed or an object was removed
    private readonly HashSet<(ushort X, ushort Y)> _selectedCells = [];
    // Objects that are still on the map after the change
    private readonly HashSet<(ushort X, ushort Y, uint Id)> _selectedStatics = [];

    public bool IsHighlighted(LandObject land)
    {
        return _selected != null && Show && _selectedCells.Contains((land.Tile.X, land.Tile.Y));
    }

    public bool IsHighlighted(StaticObject so)
    {
        var tile = so.StaticTile;
        return _selected != null && Show && _selectedStatics.Contains((tile.X, tile.Y, tile.Id));
    }

    // Called every frame, also when the window is closed or its content is not visible
    public void UpdateSelection()
    {
        if (_selected != null && !App.Client.UndoStack.Contains(_selected))
            Select(null);
    }

    private void Select(Packet[]? operation)
    {
        _selected = operation;
        _selectedCells.Clear();
        _selectedStatics.Clear();
        if (operation == null)
            return;
        // The stack holds the packets that undo the change, so X, Y is where the object is now
        // and an insert is an object that was removed
        foreach (var packet in operation)
        {
            switch (packet)
            {
                case DrawMapPacket p: _selectedCells.Add((p.X, p.Y)); break;
                case InsertStaticPacket p: _selectedCells.Add((p.X, p.Y)); break;
                case DeleteStaticPacket p: _selectedStatics.Add((p.X, p.Y, p.TileId)); break;
                case ElevateStaticPacket p: _selectedStatics.Add((p.X, p.Y, p.TileId)); break;
                case HueStaticPacket p: _selectedStatics.Add((p.X, p.Y, p.TileId)); break;
                case MoveStaticPacket p:
                    _selectedStatics.Add((p.X, p.Y, p.TileId));
                    _selectedCells.Add((p.NewX, p.NewY)); // where it was
                    break;
            }
        }
    }

    protected override void InternalDraw()
    {
        if (App.Client.UndoStack.Count == 0)
        {
            ImGui.Text(App.Lang.Get(HISTORY_EMPTY));
            return;
        }

        ImGui.TextUnformatted(string.Format(App.Lang.Get(HISTORY_OPERATIONS_1COUNT), App.Client.UndoStack.Count));
        ImGui.SameLine();
        if (ImGui.SmallButton(App.Lang.Get(CLEAR)))
        {
            ImGui.OpenPopup("Clear History");
        }
        DrawClearPopup();

        var undoCount = 0;
        if (ImGui.BeginTable("UndoTable", 3, ImGuiTableFlags.Borders | ImGuiTableFlags.RowBg | ImGuiTableFlags.ScrollY | ImGuiTableFlags.Resizable))
        {
            ImGui.TableSetupScrollFreeze(0, 1);
            ImGui.TableSetupColumn(App.Lang.Get(HISTORY_OPERATION), ImGuiTableColumnFlags.WidthStretch, 1f);
            ImGui.TableSetupColumn(App.Lang.Get(HISTORY_CHANGES), ImGuiTableColumnFlags.WidthStretch, 1.5f);
            ImGui.TableSetupColumn("##Actions", ImGuiTableColumnFlags.WidthFixed);
            ImGui.TableHeadersRow();

            var index = 0;
            foreach (var operation in App.Client.UndoStack.Take(MAX_OPERATIONS))
            {
                index++;
                ImGui.PushID(index);
                if (DrawOperation(operation))
                {
                    undoCount = index;
                }
                ImGui.PopID();
            }
            ImGui.EndTable();
        }
        // Undoing changes the stack, so do it after the table is drawn
        if (undoCount > 0)
        {
            HistoryLabels.Undo(undoCount);
        }
    }

    // Returns true when everything up to this operation should be undone
    private bool DrawOperation(Packet[] operation)
    {
        ImGui.TableNextRow();
        ImGui.TableNextColumn();
        var isSelected = ReferenceEquals(operation, _selected);
        var flags = ImGuiTreeNodeFlags.SpanAvailWidth | ImGuiTreeNodeFlags.OpenOnArrow;
        if (isSelected)
            flags |= ImGuiTreeNodeFlags.Selected;
        var open = ImGui.TreeNodeEx($"{HistoryLabels.Get(operation)}##Operation", flags);
        if (ImGui.IsItemClicked() && !ImGui.IsItemToggledOpen())
            Select(isSelected ? null : operation);
        ImGui.SetItemTooltip(App.Lang.Get(HISTORY_SELECT_TOOLTIP));

        ImGui.TableNextColumn();
        ImGui.TextUnformatted(GetSummary(operation));

        ImGui.TableNextColumn();
        if (ImGui.SmallButton(App.Lang.Get(GO_TO)))
        {
            var center = GetCenter(operation);
            App.MapManager.TilePosition = new System.Drawing.Point(center.X, center.Y);
        }
        ImGui.SameLine();
        var undo = ImGui.SmallButton(App.Lang.Get(HISTORY_UNDO_TO_HERE));
        ImGui.SetItemTooltip(App.Lang.Get(HISTORY_UNDO_TO_HERE_TOOLTIP));

        if (open)
        {
            foreach (var packet in operation.Take(MAX_DETAILS))
            {
                ImGui.TableNextRow();
                ImGui.TableNextColumn();
                GetHistory(packet, out var task, out var details);
                ImGui.TextUnformatted(task);
                ImGui.TableNextColumn();
                ImGui.TextUnformatted(details);
            }
            if (operation.Length > MAX_DETAILS)
            {
                ImGui.TableNextRow();
                ImGui.TableNextColumn();
                ImGui.TextUnformatted($"... +{operation.Length - MAX_DETAILS}");
            }
            ImGui.TreePop();
        }
        return undo;
    }

    private static void DrawClearPopup()
    {
        var open = true;
        if (ImGui.BeginPopupModal("Clear History", ref open, ImGuiWindowFlags.AlwaysAutoResize))
        {
            ImGui.Text("Are you sure you want to clear the history?\nThis operation cannot be undone.\n\n"u8);
            ImGui.Spacing();

            if (ImGui.Button("Yes", new Vector2(120, 0)))
            {
                App.Client.UndoStack.Clear();
                ImGui.CloseCurrentPopup();
            }

            ImGui.SameLine();

            if (ImGui.Button("No", new Vector2(120, 0)))
            {
                ImGui.CloseCurrentPopup();
            }

            ImGui.EndPopup();
        }
    }

    private static string GetSummary(Packet[] operation)
    {
        var parts = new List<string>();
        Add<DeleteStaticPacket>("+", OBJECTS); // the undo of an added object is a delete
        Add<InsertStaticPacket>("-", OBJECTS);
        Add<DrawMapPacket>("", LAND);
        Add<HueStaticPacket>("", HUE);
        Add<ElevateStaticPacket>("", ELEVATE_TOOL);
        Add<MoveStaticPacket>("", MOVE);
        return string.Join(", ", parts);

        void Add<T>(string sign, LangEntry name) where T : Packet
        {
            var count = operation.Count(p => p is T);
            if (count > 0)
                parts.Add($"{sign}{count} {App.Lang.Get(name)}");
        }
    }

    // Center of the area changed by the operation
    private static (int X, int Y) GetCenter(Packet[] operation)
    {
        var positions = operation.Select(GetPosition).ToArray();
        return ((positions.Min(p => p.X) + positions.Max(p => p.X)) / 2, (positions.Min(p => p.Y) + positions.Max(p => p.Y)) / 2);
    }

    private static (int X, int Y) GetPosition(Packet packet) => packet switch
    {
        DrawMapPacket p => (p.X, p.Y),
        InsertStaticPacket p => (p.X, p.Y),
        DeleteStaticPacket p => (p.X, p.Y),
        ElevateStaticPacket p => (p.X, p.Y),
        MoveStaticPacket p => (p.X, p.Y),
        HueStaticPacket p => (p.X, p.Y),
        _ => throw new ArgumentException($"Unexpected packet in history: {packet.GetType().Name}")
    };

    private static void GetHistory(Packet p, out string command, out string details)
    {
        details = "Error parsing packet"; // should never be shown

        switch (p)
        {
            case DrawMapPacket dmp:
            {
                command = "Drew Map";
                details = $"{dmp.TileId} at {dmp.X}, {dmp.Y}, {dmp.Z}";
                break;
            }
            case DeleteStaticPacket dsp:
            {
                command = "Added Static";
                details = $"{dsp.TileId} at {dsp.X}, {dsp.Y}, {dsp.Z}";
                break;
            }
            case InsertStaticPacket isp:
            {
                command = "Removed Static";
                details = $"{isp.TileId} at {isp.X}, {isp.Y}, {isp.Z}";
                break;
            }
            case MoveStaticPacket msp:
            {
                command = "Moved Static";
                details = $"{msp.TileId} from {msp.NewX}, {msp.NewY}, {msp.Z} to {msp.X}, {msp.Y}, {msp.Z}";
                break;
            }
            case ElevateStaticPacket esp:
            {
                command = "Elevated Static";
                details = $"{esp.TileId} at {esp.X}, {esp.Y}, {esp.NewZ} to {esp.X}, {esp.Y}, {esp.Z}";
                break;
            }
            case HueStaticPacket hsp:
            {
                command = "Hued Static";
                details = $"{hsp.TileId} at {hsp.X}, {hsp.Y}, {hsp.Z} from hue {hsp.NewHue} to hue {hsp.Hue}";
                break;
            }
            default:
            {
                command = "Unknown";
                break;
            }
        }
    }
}

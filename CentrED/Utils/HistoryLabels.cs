using System.Runtime.CompilerServices;
using CentrED.Network;
using static CentrED.CentrED;

namespace CentrED.Utils;

// Remembers which tool made each operation of the undo history, the client only stores the packets
public static class HistoryLabels
{
    private static readonly ConditionalWeakTable<Packet[], string> _labels = new();

    public static string Get(Packet[] operation) => _labels.TryGetValue(operation, out var label) ? label : "?";

    // Called every frame: new operations take the name of the active tool
    public static void Update()
    {
        foreach (var operation in App.Client.UndoStack)
        {
            if (!_labels.TryAdd(operation, App.MapManager.ActiveTool.Name))
                break;
        }
    }

    public static void Undo(int count = 1)
    {
        Update();
        var undone = App.Client.UndoStack.Take(count).ToArray();
        App.Client.Undo(count);
        // The operation undone last is on top
        CopyLabels(undone.Reverse(), App.Client.RedoStack);
    }

    public static void Redo()
    {
        var redone = App.Client.RedoStack.Take(1).ToArray();
        App.Client.Redo();
        CopyLabels(redone, App.Client.UndoStack);
    }

    private static void CopyLabels(IEnumerable<Packet[]> from, IEnumerable<Packet[]> to)
    {
        foreach (var (source, target) in from.Zip(to))
        {
            _labels.AddOrUpdate(target, Get(source));
        }
    }
}

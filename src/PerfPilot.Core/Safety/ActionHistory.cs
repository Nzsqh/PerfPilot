using System.Text.Json;
using PerfPilot.Core.Common;

namespace PerfPilot.Core.Safety;

public sealed record HistoryEntry(
    DateTime Timestamp,
    string Category,
    string Message,
    bool Success,
    Guid? UndoId = null);

/// <summary>
/// Historique local des actions (une ligne JSON par action). Rien n'est envoyé hors du PC.
/// </summary>
public sealed class ActionHistory
{
    private readonly string _path;
    private readonly object _lock = new();

    public ActionHistory(string? path = null) => _path = path ?? AppPaths.HistoryFile;

    public event EventHandler<HistoryEntry>? EntryAdded;

    public void Add(string category, string message, bool success, Guid? undoId = null)
    {
        var entry = new HistoryEntry(DateTime.Now, category, message, success, undoId);
        lock (_lock)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
            File.AppendAllText(_path, JsonSerializer.Serialize(entry, JsonFile.Options).ReplaceLineEndings(" ") + Environment.NewLine);
        }

        EntryAdded?.Invoke(this, entry);
    }

    public IReadOnlyList<HistoryEntry> Load(int max = 500)
    {
        lock (_lock)
        {
            if (!File.Exists(_path))
            {
                return [];
            }

            var result = new List<HistoryEntry>();
            foreach (var line in File.ReadLines(_path).Reverse().Take(max))
            {
                try
                {
                    var entry = JsonSerializer.Deserialize<HistoryEntry>(line, JsonFile.Options);
                    if (entry is not null)
                    {
                        result.Add(entry);
                    }
                }
                catch (JsonException)
                {
                }
            }

            return result;
        }
    }

    public void Clear()
    {
        lock (_lock)
        {
            if (File.Exists(_path))
            {
                File.Delete(_path);
            }
        }
    }
}

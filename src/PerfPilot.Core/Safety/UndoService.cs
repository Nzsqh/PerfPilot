using PerfPilot.Core.Common;

namespace PerfPilot.Core.Safety;

/// <summary>Sauvegarde d'un état modifié, permettant de l'annuler plus tard.</summary>
public sealed class UndoRecord
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public DateTime CreatedAt { get; init; } = DateTime.Now;
    public required string Kind { get; init; }

    /// <summary>Description lisible (déjà traduite au moment de l'action).</summary>
    public required string Description { get; init; }

    public Dictionary<string, string?> Data { get; init; } = [];
    public bool Undone { get; set; }
}

public interface IUndoHandler
{
    string Kind { get; }

    bool Undo(UndoRecord record);
}

/// <summary>
/// Conserve la liste des modifications réversibles (fichier JSON local) et sait les annuler.
/// </summary>
public sealed class UndoService
{
    private readonly string _path;
    private readonly Dictionary<string, IUndoHandler> _handlers = new(StringComparer.Ordinal);
    private readonly List<UndoRecord> _records;
    private readonly object _lock = new();

    public UndoService(string? path = null)
    {
        _path = path ?? AppPaths.UndoFile;
        _records = JsonFile.Read<List<UndoRecord>>(_path) ?? [];
    }

    public event EventHandler? Changed;

    public void Register(IUndoHandler handler) => _handlers[handler.Kind] = handler;

    public IReadOnlyList<UndoRecord> Records
    {
        get
        {
            lock (_lock)
            {
                return _records.OrderByDescending(r => r.CreatedAt).ToList();
            }
        }
    }

    public UndoRecord Add(string kind, string description, Dictionary<string, string?> data)
    {
        var record = new UndoRecord { Kind = kind, Description = description, Data = data };
        lock (_lock)
        {
            _records.Add(record);
            Save();
        }

        Changed?.Invoke(this, EventArgs.Empty);
        return record;
    }

    public bool Undo(Guid id)
    {
        UndoRecord? record;
        lock (_lock)
        {
            record = _records.FirstOrDefault(r => r.Id == id);
        }

        if (record is null || record.Undone || !_handlers.TryGetValue(record.Kind, out var handler))
        {
            return false;
        }

        var ok = handler.Undo(record);
        if (ok)
        {
            lock (_lock)
            {
                record.Undone = true;
                Save();
            }

            Changed?.Invoke(this, EventArgs.Empty);
        }

        return ok;
    }

    private void Save() => JsonFile.Write(_path, _records.OrderByDescending(r => r.CreatedAt).Take(500).ToList());
}

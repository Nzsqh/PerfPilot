using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PerfPilot.App.Services;
using PerfPilot.Core.Safety;

namespace PerfPilot.App.ViewModels;

public sealed record HistoryRow(string Time, string Category, string Message, bool Success);

public sealed partial class UndoRowViewModel : ObservableObject
{
    public UndoRowViewModel(UndoRecord record) => Record = record;

    public UndoRecord Record { get; }
    public string Time => Record.CreatedAt.ToString("g", System.Globalization.CultureInfo.CurrentUICulture);
    public string Description => Record.Description;
    public bool CanUndo => !Record.Undone;
}

/// <summary>Historique des actions et annulation des optimisations réversibles.</summary>
public sealed partial class HistoryViewModel : ViewModelBase
{
    public HistoryViewModel(AppServices services)
        : base(services)
    {
    }

    public ObservableCollection<HistoryRow> Entries { get; } = [];
    public ObservableCollection<UndoRowViewModel> UndoItems { get; } = [];

    [ObservableProperty] private bool _hasUndo;

    protected override void OnActivated() => Refresh();

    protected override void OnLanguageChanged() => Refresh();

    [RelayCommand]
    private void Refresh()
    {
        Entries.Clear();
        foreach (var e in Services.History.Load())
        {
            Entries.Add(new HistoryRow(e.Timestamp.ToString("g", System.Globalization.CultureInfo.CurrentUICulture), T("history.cat." + e.Category), e.Message, e.Success));
        }

        UndoItems.Clear();
        foreach (var r in Services.Undo.Records.Where(r => !r.Undone))
        {
            UndoItems.Add(new UndoRowViewModel(r));
        }

        HasUndo = UndoItems.Count > 0;
    }

    [RelayCommand]
    private void Undo(UndoRowViewModel? row)
    {
        if (row is null || !Services.Dialogs.Confirm(T("history.undo.title"), F("history.undo.message", row.Description)))
        {
            return;
        }

        var ok = Services.Undo.Undo(row.Record.Id);
        Services.History.Add("undo", F("history.undo.done", row.Description), ok);
        StatusMessage = ok ? F("history.undo.done", row.Description) : T("history.undo.failed");
        Refresh();
    }

    [RelayCommand]
    private void Clear()
    {
        if (Services.Dialogs.Confirm(T("history.clear.title"), T("history.clear.message")))
        {
            Services.History.Clear();
            Refresh();
        }
    }
}

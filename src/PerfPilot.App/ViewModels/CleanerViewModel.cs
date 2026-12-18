using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PerfPilot.App.Services;
using PerfPilot.Core.Cleaning;
using PerfPilot.Core.Common;

namespace PerfPilot.App.ViewModels;

public sealed partial class CleanupItemViewModel : ObservableObject
{
    public CleanupItemViewModel(CleanupTarget target) => Target = target;

    public CleanupTarget Target { get; }

    [ObservableProperty] private bool _isSelected;
    [ObservableProperty] private string _name = string.Empty;
    [ObservableProperty] private string _description = string.Empty;
    [ObservableProperty] private string? _warning;
    [ObservableProperty] private string _sizeText = "—";
    [ObservableProperty] private string? _statusText;
    [ObservableProperty] private CleanupScanResult? _scan;
}

/// <summary>Nettoyage : analyse (espace récupérable) puis suppression (espace réellement libéré).</summary>
public sealed partial class CleanerViewModel : ViewModelBase
{
    public CleanerViewModel(AppServices services)
        : base(services)
    {
        foreach (var target in CleanupCatalog.All)
        {
            Items.Add(new CleanupItemViewModel(target) { IsSelected = !target.OptIn });
        }

        RefreshTexts();
    }

    public ObservableCollection<CleanupItemViewModel> Items { get; } = [];

    [ObservableProperty] private string _totalText = "—";
    [ObservableProperty] private string? _resultText;
    [ObservableProperty] private bool _hasScan;

    protected override void OnLanguageChanged() => RefreshTexts();

    private void RefreshTexts()
    {
        foreach (var item in Items)
        {
            item.Name = T(item.Target.NameKey);
            item.Description = T(item.Target.DescriptionKey);
            item.Warning = item.Target.WarningKey is null ? null : T(item.Target.WarningKey);
            if (item.Target.RequiresAdmin && !AdminHelper.IsElevated)
            {
                item.StatusText = T("clean.status.needsAdmin");
            }
        }
    }

    [RelayCommand]
    private Task ScanAsync() => RunBusyAsync(async () =>
    {
        ResultText = null;
        StatusMessage = T("clean.scanning");
        var lang = Services.Localizer.Language;
        foreach (var item in Items)
        {
            var scan = await Task.Run(() => Services.Cleanup.Scan(item.Target));
            item.Scan = scan;
            item.SizeText = scan.Status == ScanStatus.Ok ? ByteSize.Format(scan.TotalBytes, lang) : "—";
            item.StatusText = scan.Status switch
            {
                ScanStatus.Ok => F("clean.status.files", scan.FileCount),
                ScanStatus.NothingFound => T("clean.status.empty"),
                ScanStatus.NeedsAdmin => T("clean.status.needsAdmin"),
                ScanStatus.BlockedByRunningProcess => F("clean.status.blocked", scan.BlockingProcess ?? "?"),
                _ => null,
            };
        }

        UpdateTotal();
        HasScan = true;
        StatusMessage = null;
    });

    [RelayCommand]
    private void ToggleItem() => UpdateTotal();

    private void UpdateTotal()
    {
        var total = Items.Where(i => i.IsSelected && i.Scan?.Status == ScanStatus.Ok).Sum(i => i.Scan!.TotalBytes);
        TotalText = ByteSize.Format(total, Services.Localizer.Language);
    }

    [RelayCommand]
    private async Task CleanAsync()
    {
        if (!HasScan)
        {
            await ScanAsync();
        }

        var selected = Items.Where(i => i.IsSelected && i.Scan?.Status == ScanStatus.Ok).ToList();
        if (selected.Count == 0)
        {
            Services.Dialogs.Info(T("clean.title"), T("clean.nothingSelected"));
            return;
        }

        var lang = Services.Localizer.Language;
        var details = selected.Select(i => $"{i.Name} — {ByteSize.Format(i.Scan!.TotalBytes, lang)}").ToList();
        details.AddRange(selected.Where(i => i.Warning is not null).Select(i => "⚠ " + i.Warning));
        if (!Services.Dialogs.Confirm(T("clean.confirm.title"), T("clean.confirm.message"), details))
        {
            return;
        }

        await RunBusyAsync(async () =>
        {
            StatusMessage = T("clean.cleaning");
            var freeBefore = SystemDriveFree();
            long freed = 0;
            int skipped = 0;
            foreach (var item in selected)
            {
                var run = await Task.Run(() => Services.Cleanup.Clean(item.Scan!));
                freed += run.FreedBytes;
                skipped += run.SkippedFiles;
                Services.History.Add("cleanup", F("clean.history", item.Name, ByteSize.Format(run.FreedBytes, lang), run.SkippedFiles), true);
                item.SizeText = "—";
                item.StatusText = F("clean.status.done", ByteSize.Format(run.FreedBytes, lang));
                item.Scan = null;
            }

            var freeAfter = SystemDriveFree();
            ResultText = F("clean.result", ByteSize.Format(freed, lang), skipped, ByteSize.Format(Math.Max(0, freeAfter - freeBefore), lang));
            HasScan = false;
            UpdateTotal();
            StatusMessage = null;
        });
    }

    private static long SystemDriveFree()
    {
        try
        {
            return new DriveInfo(Path.GetPathRoot(Environment.SystemDirectory) ?? "C:\\").AvailableFreeSpace;
        }
        catch (IOException)
        {
            return 0;
        }
    }
}

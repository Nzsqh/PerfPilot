using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PerfPilot.App.Services;
using PerfPilot.Core.Common;
using PerfPilot.Core.Optimization;

namespace PerfPilot.App.ViewModels;

public sealed partial class ActionItemViewModel : ObservableObject
{
    public ActionItemViewModel(OptimizationAction action)
    {
        Action = action;
        _isSelected = action.SelectedByDefault;
    }

    public OptimizationAction Action { get; }

    [ObservableProperty] private bool _isSelected;

    public string Title => Action.Title;
    public string Justification => Action.Justification;
    public bool IsSensitive => Action.IsSensitive;
    public bool IsReversible => Action.IsReversible;
}

/// <summary>« Optimiser mon PC » : analyse → résumé → confirmation → application → mesures avant/après.</summary>
public sealed partial class OptimizeViewModel : ViewModelBase
{
    private readonly Action<string> _navigate;
    private OptimizationPlan? _plan;

    public OptimizeViewModel(AppServices services, Action<string> navigate)
        : base(services) => _navigate = navigate;

    public ObservableCollection<ActionItemViewModel> Actions { get; } = [];
    public ObservableCollection<string> ManualAdvice { get; } = [];
    public ObservableCollection<string> Report { get; } = [];

    [ObservableProperty] private bool _hasPlan;
    [ObservableProperty] private bool _nothingToDo;
    [ObservableProperty] private bool _hasReport;
    [ObservableProperty] private string _beforeAfter = string.Empty;

    [RelayCommand]
    private Task AnalyzeAsync() => RunBusyAsync(async () =>
    {
        HasReport = false;
        Report.Clear();
        StatusMessage = T("opt.analyzing");
        _plan = await Task.Run(() => Services.Planner.Analyze());
        Actions.Clear();
        foreach (var action in _plan.Actions)
        {
            Actions.Add(new ActionItemViewModel(action));
        }

        ManualAdvice.Clear();
        foreach (var rec in _plan.ManualRecommendations)
        {
            ManualAdvice.Add($"{T(rec.TitleKey)} — {F(rec.DetailKey, [.. rec.DetailArgs])}");
        }

        HasPlan = true;
        NothingToDo = Actions.Count == 0;
        StatusMessage = null;
    });

    [RelayCommand]
    private async Task ApplyAsync()
    {
        if (_plan is null)
        {
            return;
        }

        var selected = Actions.Where(a => a.IsSelected).Select(a => a.Action).ToList();
        if (selected.Count == 0)
        {
            Services.Dialogs.Info(T("opt.title"), T("opt.noneSelected"));
            return;
        }

        // Résumé complet des modifications avant application.
        var details = selected.Select(a => (a.IsSensitive ? "⚠ " : "• ") + a.Title + (a.IsReversible ? " " + T("opt.reversibleTag") : string.Empty)).ToList();
        var sensitive = selected.Any(a => a.IsSensitive);
        if (sensitive && Services.Settings.CreateRestorePoints)
        {
            details.Add(AdminHelper.IsElevated ? T("opt.restorePointWill") : T("opt.restorePointNeedsAdmin"));
        }

        if (!Services.Dialogs.Confirm(T("opt.confirm.title"), sensitive ? T("opt.confirm.sensitive") : T("opt.confirm.message"), details))
        {
            return;
        }

        await RunBusyAsync(async () =>
        {
            StatusMessage = T("opt.applying");
            var report = await Task.Run(() => Services.Planner.Apply(_plan, selected, Services.Settings.CreateRestorePoints));
            Report.Clear();
            if (report.RestorePoint is not null)
            {
                Report.Add(T("restore." + report.RestorePoint));
            }

            foreach (var (_, outcome) in report.Results)
            {
                Report.Add((outcome.Success ? "✔ " : "✖ ") + outcome.Message);
            }

            var lang = Services.Localizer.Language;
            BeforeAfter = F("opt.beforeAfter",
                ByteSize.Format(report.Before.SystemDriveFreeBytes, lang), ByteSize.Format(report.After.SystemDriveFreeBytes, lang),
                ByteSize.Format(report.Before.AvailableRamBytes, lang), ByteSize.Format(report.After.AvailableRamBytes, lang),
                report.Before.EnabledStartupItems, report.After.EnabledStartupItems);
            HasReport = true;
            HasPlan = false;
            Actions.Clear();
            StatusMessage = null;
        });
    }

    [RelayCommand]
    private void OpenHistory() => _navigate("history");
}

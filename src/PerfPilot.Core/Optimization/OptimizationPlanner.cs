using PerfPilot.Core.Cleaning;
using PerfPilot.Core.Common;
using PerfPilot.Core.Diagnostics;
using PerfPilot.Core.Gaming;
using PerfPilot.Core.Localization;
using PerfPilot.Core.Monitoring;
using PerfPilot.Core.Safety;
using PerfPilot.Core.Startup;

namespace PerfPilot.Core.Optimization;

public sealed record ActionOutcome(bool Success, string Message, long FreedBytes = 0);

/// <summary>Action proposée par l'analyse « Optimiser mon PC ».</summary>
public sealed class OptimizationAction
{
    public required string Id { get; init; }
    public required string Title { get; init; }
    public required string Justification { get; init; }
    public bool IsSensitive { get; init; }
    public bool IsReversible { get; init; }
    public bool RequiresAdmin { get; init; }
    public bool SelectedByDefault { get; init; } = true;
    public long EstimatedBytes { get; init; }
    public required Func<ActionOutcome> Execute { get; init; }
}

public sealed record Measurements(long SystemDriveFreeBytes, long AvailableRamBytes, int EnabledStartupItems);

public sealed record OptimizationPlan(IReadOnlyList<OptimizationAction> Actions, IReadOnlyList<Recommendation> ManualRecommendations, Measurements Before);

public sealed record OptimizationReport(Measurements Before, Measurements After, IReadOnlyList<(OptimizationAction Action, ActionOutcome Outcome)> Results, RestorePointResult? RestorePoint);

/// <summary>
/// Analyse complète puis proposition d'actions adaptées au PC : seulement ce qui est
/// mesurablement utile (fichiers réellement présents, réglages réellement défavorables).
/// Rien n'est appliqué sans validation de l'utilisateur.
/// </summary>
public sealed class OptimizationPlanner
{
    private readonly CleanupEngine _cleanup;
    private readonly StartupManager _startup;
    private readonly PowerPlanService _power;
    private readonly MemoryService _memory;
    private readonly DiagnosticsService _diagnostics;
    private readonly UndoService _undo;
    private readonly ActionHistory _history;
    private readonly RestorePointService _restore;
    private readonly Localizer _t;

    public OptimizationPlanner(CleanupEngine cleanup, StartupManager startup, PowerPlanService power, MemoryService memory,
        DiagnosticsService diagnostics, UndoService undo, ActionHistory history, RestorePointService restore, Localizer localizer)
    {
        _cleanup = cleanup;
        _startup = startup;
        _power = power;
        _memory = memory;
        _diagnostics = diagnostics;
        _undo = undo;
        _history = history;
        _restore = restore;
        _t = localizer;
    }

    public Measurements Measure()
    {
        var systemRoot = Path.GetPathRoot(Environment.SystemDirectory) ?? "C:\\";
        long free = 0;
        try
        {
            free = new DriveInfo(systemRoot).AvailableFreeSpace;
        }
        catch (IOException)
        {
        }

        var snapshot = _memory.GetSnapshot();
        var startupCount = _startup.GetEntries().Count(e => e.Enabled);
        return new Measurements(free, snapshot.AvailableBytes, startupCount);
    }

    public OptimizationPlan Analyze(CancellationToken cancellationToken = default)
    {
        var before = Measure();
        var actions = new List<OptimizationAction>();

        // 1. Nettoyage (cibles sûres, non optionnelles).
        foreach (var target in CleanupCatalog.All.Where(t => !t.OptIn))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var scan = _cleanup.Scan(target, cancellationToken);
            if (scan.Status != ScanStatus.Ok || scan.TotalBytes < 1024 * 1024)
            {
                continue;
            }

            actions.Add(new OptimizationAction
            {
                Id = "clean-" + target.Id,
                Title = _t.Format("opt.clean", _t[target.NameKey], ByteSize.Format(scan.TotalBytes, _t.Language)),
                Justification = _t.Format("opt.clean.why", scan.FileCount),
                EstimatedBytes = scan.TotalBytes,
                RequiresAdmin = target.RequiresAdmin,
                SelectedByDefault = target.Category != CleanupCategory.RecycleBin,
                Execute = () =>
                {
                    var run = _cleanup.Clean(scan);
                    var message = _t.Format("opt.clean.done", _t[target.NameKey], ByteSize.Format(run.FreedBytes, _t.Language), run.SkippedFiles);
                    _history.Add("cleanup", message, true);
                    return new ActionOutcome(true, message, run.FreedBytes);
                },
            });
        }

        // 2. Programmes de démarrage dont le retard a été MESURÉ par Windows.
        foreach (var entry in _startup.GetEntries().Where(e => e.Enabled && e.MeasuredDelay >= TimeSpan.FromSeconds(1)))
        {
            if (entry.RequiresAdmin && !AdminHelper.IsElevated)
            {
                continue;
            }

            actions.Add(new OptimizationAction
            {
                Id = "startup-" + entry.Source + "-" + entry.Name,
                Title = _t.Format("opt.startup", entry.Name),
                Justification = _t.Format("opt.startup.why", entry.MeasuredDelay!.Value.TotalSeconds.ToString("0.0", _t.Culture)),
                IsSensitive = true,
                IsReversible = true,
                RequiresAdmin = entry.RequiresAdmin,
                SelectedByDefault = false,
                Execute = () =>
                {
                    var ok = _startup.SetEnabled(entry, false, _t.Format("startup.history.disabled", entry.Name));
                    return new ActionOutcome(ok, ok ? _t.Format("startup.history.disabled", entry.Name) : _t["common.failed"]);
                },
            });
        }

        // 3. Mode « Économie d'énergie » sur secteur : pénalise fortement les performances.
        if (_power.GetActive() == PowerPlanService.PowerSaver && !_power.IsOnBattery() && _power.Exists(PowerPlanService.Balanced))
        {
            actions.Add(new OptimizationAction
            {
                Id = "power-balanced",
                Title = _t["opt.power"],
                Justification = _t["opt.power.why"],
                IsSensitive = true,
                IsReversible = true,
                Execute = () =>
                {
                    var previous = _power.GetActive();
                    var ok = _power.SetActive(PowerPlanService.Balanced);
                    if (ok)
                    {
                        var record = _undo.Add(PowerPlanService.KindName, _t["opt.power"], new() { ["previous"] = previous?.ToString() });
                        _history.Add("power", _t["opt.power"], true, record.Id);
                    }

                    return new ActionOutcome(ok, ok ? _t["opt.power"] : _t["common.failed"]);
                },
            });
        }

        // 4. Mode Jeu natif de Windows désactivé.
        var info = _diagnostics.Collect(before.EnabledStartupItems);
        if (info.GameModeEnabled == false)
        {
            actions.Add(new OptimizationAction
            {
                Id = "windows-game-mode",
                Title = _t["opt.gameMode"],
                Justification = _t["opt.gameMode.why"],
                IsReversible = true,
                Execute = () =>
                {
                    var backup = WindowsSettings.EnableWindowsGameMode();
                    var record = _undo.Add(RegistryBackup.KindName, _t["opt.gameMode"], backup);
                    _history.Add("gaming", _t["opt.gameMode"], true, record.Id);
                    return new ActionOutcome(true, _t["opt.gameMode"]);
                },
            });
        }

        // 5. Liste de veille : seulement si la mémoire libre est réellement épuisée.
        var memory = _memory.GetSnapshot();
        if (MemoryService.IsStandbyPurgeRelevant(memory) && AdminHelper.IsElevated)
        {
            actions.Add(new OptimizationAction
            {
                Id = "purge-standby",
                Title = _t["opt.standby"],
                Justification = _t.Format("opt.standby.why", ByteSize.Format(memory.FreeBytes, _t.Language), ByteSize.Format(memory.StandbyBytes, _t.Language)),
                RequiresAdmin = true,
                SelectedByDefault = false,
                Execute = () =>
                {
                    var r = _memory.PurgeStandbyList();
                    var message = _t.Format("memory.purge.result", ByteSize.Format(r.FreeBefore, _t.Language), ByteSize.Format(r.FreeAfter, _t.Language));
                    _history.Add("memory", message, r.Success);
                    return new ActionOutcome(r.Success, r.Success ? message : _t[r.MessageKey]);
                },
            });
        }

        var manual = RecommendationEngine.Analyze(info, DateTime.Now)
            .Where(r => r.Target is RecommendationTarget.Manual)
            .ToList();

        return new OptimizationPlan(actions, manual, before);
    }

    public OptimizationReport Apply(OptimizationPlan plan, IReadOnlyCollection<OptimizationAction> selected, bool createRestorePoint)
    {
        RestorePointResult? restore = null;
        if (createRestorePoint && selected.Any(a => a.IsSensitive))
        {
            restore = _restore.Create("PerfPilot - " + _t["opt.restorePointName"]);
            _history.Add("safety", _t["restore." + restore.Value.ToString()], restore == RestorePointResult.Created);
        }

        var results = new List<(OptimizationAction, ActionOutcome)>();
        foreach (var action in selected)
        {
            ActionOutcome outcome;
            try
            {
                outcome = action.Execute();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
            {
                outcome = new ActionOutcome(false, ex.Message);
            }

            results.Add((action, outcome));
        }

        return new OptimizationReport(plan.Before, Measure(), results, restore);
    }
}

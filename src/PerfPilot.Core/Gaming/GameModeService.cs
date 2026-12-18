using System.Diagnostics;
using Microsoft.Win32.SafeHandles;
using PerfPilot.Core.Common;
using PerfPilot.Core.Native;
using PerfPilot.Core.Processes;
using PerfPilot.Core.Safety;

namespace PerfPilot.Core.Gaming;

public sealed record SuspendedProcess(int Pid, string Name, DateTime? StartTime);

/// <summary>État d'une session de Mode Gaming, enregistré sur disque pour pouvoir tout restaurer même après un plantage.</summary>
public sealed class GameSession
{
    public DateTime StartedAt { get; set; } = DateTime.Now;
    public string? GameName { get; set; }
    public int? GamePid { get; set; }
    public DateTime? GameStart { get; set; }
    public Guid ProfileId { get; set; }
    public string ProfileName { get; set; } = string.Empty;
    public Guid? PreviousPowerPlan { get; set; }
    public Guid? AppliedPowerPlan { get; set; }
    public Dictionary<string, string?>? ToastBackup { get; set; }
    public List<SuspendedProcess> Suspended { get; set; } = [];
    public List<string> Closed { get; set; } = [];
}

public sealed record DetectedGame(int Pid, string Name, string Path, DateTime? StartTime);

/// <summary>
/// Mode Gaming : applique un profil (mode d'alimentation, notifications, mise en pause
/// d'applications choisies par l'utilisateur) puis restaure TOUT à la fin de la partie.
/// Les processus protégés (système, pilotes, anti-triche, launchers...) ne sont jamais touchés.
/// </summary>
public sealed class GameModeService
{
    private readonly PowerPlanService _power;
    private readonly ProcessClassifier _classifier;
    private readonly ProcessController _controller;
    private readonly ActionHistory _history;
    private readonly Func<string, string> _t;
    private GameSession? _session;

    public GameModeService(PowerPlanService power, ProcessClassifier classifier, ProcessController controller, ActionHistory history, Func<string, string> translate)
    {
        _power = power;
        _classifier = classifier;
        _controller = controller;
        _history = history;
        _t = translate;
        _session = JsonFile.Read<GameSession>(AppPaths.GameSessionFile);
    }

    public event EventHandler? StateChanged;

    public bool IsActive => _session is not null;

    public GameSession? Session => _session;

    /// <summary>Repère les jeux en cours d'exécution (dossiers de jeux connus ou profils de l'utilisateur).</summary>
    public IReadOnlyList<DetectedGame> DetectRunningGames()
    {
        var games = new List<DetectedGame>();
        foreach (var process in Process.GetProcesses())
        {
            using (process)
            {
                try
                {
                    if (process.SessionId == 0)
                    {
                        continue;
                    }

                    var path = QueryPath(process.Id);
                    if (path is null)
                    {
                        continue;
                    }

                    var facts = new ProcessFacts { Pid = process.Id, Name = process.ProcessName, Path = path, SessionId = process.SessionId };
                    if (_classifier.IsGame(facts))
                    {
                        games.Add(new DetectedGame(process.Id, process.ProcessName, path, ProcessController.GetCreationTime(process.Id)));
                    }
                }
                catch (InvalidOperationException)
                {
                }
            }
        }

        return games;
    }

    public IReadOnlyList<string> Activate(GameProfile profile, DetectedGame? game, IReadOnlyList<ProcessEntry> processes)
    {
        if (_session is not null)
        {
            return [];
        }

        var log = new List<string>();
        var session = new GameSession
        {
            GameName = game?.Name,
            GamePid = game?.Pid,
            GameStart = game?.StartTime,
            ProfileId = profile.Id,
            ProfileName = profile.Name,
        };

        // 1. Mode d'alimentation (uniquement un mode existant sur ce PC).
        if (profile.PowerPlan == PowerPlanChoice.BestPerformance)
        {
            var best = _power.GetBestPerformancePlan();
            var current = _power.GetActive();
            if (best is not null && current != best && _power.SetActive(best.Value))
            {
                session.PreviousPowerPlan = current;
                session.AppliedPowerPlan = best;
                log.Add(_t("gaming.log.power"));
            }
            else if (best is null)
            {
                log.Add(_t("gaming.log.noPowerPlan"));
            }
        }

        // 2. Notifications.
        if (profile.DisableNotifications && WindowsSettings.AreToastsEnabled())
        {
            session.ToastBackup = WindowsSettings.SetToastsEnabled(false);
            log.Add(_t("gaming.log.notifications"));
        }

        // Sauvegarde immédiate : en cas de plantage, la restauration reste possible.
        Save(session);

        // 3. Applications choisies par l'utilisateur, jamais un processus protégé.
        var suspendSet = profile.SuspendProcesses.Select(GameProfileStore.NormalizeExecutable).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var closeSet = profile.CloseProcesses.Select(GameProfileStore.NormalizeExecutable).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var entry in processes)
        {
            var exe = entry.Facts.Name + ".exe";
            if (!entry.Assessment.CanTerminate || entry.Facts.Pid == game?.Pid)
            {
                if (suspendSet.Contains(exe) || closeSet.Contains(exe))
                {
                    log.Add(string.Format(_t("gaming.log.protectedSkipped"), exe));
                }

                continue;
            }

            if (closeSet.Contains(exe))
            {
                if (ProcessController.CloseGracefully(entry.Facts.Pid) == ProcessActionResult.Success)
                {
                    session.Closed.Add(exe);
                    log.Add(string.Format(_t("gaming.log.closed"), exe));
                }
            }
            else if (suspendSet.Contains(exe) && _controller.Suspend(entry) == ProcessActionResult.Success)
            {
                session.Suspended.Add(new SuspendedProcess(entry.Facts.Pid, exe, entry.StartTime));
                log.Add(string.Format(_t("gaming.log.suspended"), exe));
            }
        }

        Save(session);
        _session = session;
        _history.Add("gaming", string.Format(_t("gaming.history.on"), profile.Name, game?.Name ?? "-"), true);
        StateChanged?.Invoke(this, EventArgs.Empty);
        return log;
    }

    /// <summary>Restaure tous les paramètres modifiés par la session en cours (ou interrompue).</summary>
    public IReadOnlyList<string> Deactivate()
    {
        var session = _session;
        if (session is null)
        {
            return [];
        }

        var log = new List<string>();
        foreach (var suspended in session.Suspended)
        {
            var start = ProcessController.GetCreationTime(suspended.Pid);
            if (start is not null && (suspended.StartTime is null || start == suspended.StartTime))
            {
                ProcessController.Resume(suspended.Pid);
                log.Add(string.Format(_t("gaming.log.resumed"), suspended.Name));
            }
        }

        if (session.ToastBackup is not null && RegistryBackup.Restore(session.ToastBackup))
        {
            log.Add(_t("gaming.log.notificationsRestored"));
        }

        // On ne remet l'ancien mode que si l'utilisateur ne l'a pas changé entre-temps.
        if (session.PreviousPowerPlan is not null && _power.GetActive() == session.AppliedPowerPlan && _power.SetActive(session.PreviousPowerPlan.Value))
        {
            log.Add(_t("gaming.log.powerRestored"));
        }

        if (session.Closed.Count > 0)
        {
            log.Add(string.Format(_t("gaming.log.closedNotReopened"), string.Join(", ", session.Closed)));
        }

        try
        {
            File.Delete(AppPaths.GameSessionFile);
        }
        catch (IOException)
        {
        }

        _session = null;
        _history.Add("gaming", _t("gaming.history.off"), true);
        StateChanged?.Invoke(this, EventArgs.Empty);
        return log;
    }

    /// <summary>Vrai si le jeu suivi par la session s'est terminé.</summary>
    public bool HasTrackedGameExited()
    {
        if (_session?.GamePid is not int pid)
        {
            return false;
        }

        var start = ProcessController.GetCreationTime(pid);
        return start is null || (_session.GameStart is not null && start != _session.GameStart);
    }

    private static void Save(GameSession session) => JsonFile.Write(AppPaths.GameSessionFile, session);

    private static string? QueryPath(int pid)
    {
        using SafeProcessHandle handle = NativeMethods.OpenProcess(NativeMethods.PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
        if (handle.IsInvalid)
        {
            return null;
        }

        var buffer = new char[1024];
        uint size = (uint)buffer.Length;
        return NativeMethods.QueryFullProcessImageName(handle, 0, buffer, ref size) ? new string(buffer, 0, (int)size) : null;
    }
}

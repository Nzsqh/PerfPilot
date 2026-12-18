using PerfPilot.Core.Cleaning;
using PerfPilot.Core.Diagnostics;
using PerfPilot.Core.Gaming;
using PerfPilot.Core.Localization;
using PerfPilot.Core.Monitoring;
using PerfPilot.Core.Optimization;
using PerfPilot.Core.Processes;
using PerfPilot.Core.Safety;
using PerfPilot.Core.Settings;
using PerfPilot.Core.Startup;

namespace PerfPilot.App.Services;

/// <summary>Racine de composition : crée une seule fois chaque service de l'application.</summary>
public sealed class AppServices : IDisposable
{
    public AppServices()
    {
        Settings = AppSettings.Load();
        Localizer = Localizer.Instance;
        Localizer.SetLanguage(Settings.Language);

        History = new ActionHistory();
        Undo = new UndoService();
        Power = new PowerPlanService();
        Undo.Register(new RegistryBackup());
        Undo.Register(Power);

        ProfileStore = new GameProfileStore();
        Profiles = ProfileStore.Load();
        Classifier = new ProcessClassifier(() => Profiles
            .Where(p => !p.IsDefault)
            .Select(p => p.Executable)
            .ToHashSet(StringComparer.OrdinalIgnoreCase));

        Monitor = new SystemMonitor();
        Memory = new MemoryService();
        Processes = new ProcessMonitor(Classifier);
        ProcessController = new ProcessController();
        Cleanup = new CleanupEngine();
        Startup = new StartupManager(Undo, History);
        Diagnostics = new DiagnosticsService(Power);
        RestorePoints = new RestorePointService();
        GameMode = new GameModeService(Power, Classifier, ProcessController, History, key => Localizer[key]);
        Planner = new OptimizationPlanner(Cleanup, Startup, Power, Memory, Diagnostics, Undo, History, RestorePoints, Localizer);
        Dialogs = new DialogService();
    }

    public AppSettings Settings { get; }
    public Localizer Localizer { get; }
    public ActionHistory History { get; }
    public UndoService Undo { get; }
    public PowerPlanService Power { get; }
    public GameProfileStore ProfileStore { get; }
    public List<GameProfile> Profiles { get; }
    public ProcessClassifier Classifier { get; }
    public SystemMonitor Monitor { get; }
    public MemoryService Memory { get; }
    public ProcessMonitor Processes { get; }
    public ProcessController ProcessController { get; }
    public CleanupEngine Cleanup { get; }
    public StartupManager Startup { get; }
    public DiagnosticsService Diagnostics { get; }
    public RestorePointService RestorePoints { get; }
    public GameModeService GameMode { get; }
    public OptimizationPlanner Planner { get; }
    public DialogService Dialogs { get; }

    /// <summary>Verrou partagé : un seul échantillonnage de processus à la fois.</summary>
    public SemaphoreSlim ProcessLock { get; } = new(1, 1);

    public string T(string key) => Localizer[key];

    public string F(string key, params object[] args) => Localizer.Format(key, args);

    public void Dispose()
    {
        Monitor.Dispose();
        Memory.Dispose();
        ProcessLock.Dispose();
    }
}

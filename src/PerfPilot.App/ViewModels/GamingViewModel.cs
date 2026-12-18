using System.Collections.ObjectModel;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PerfPilot.App.Services;
using PerfPilot.Core.Gaming;

namespace PerfPilot.App.ViewModels;

public sealed partial class GameProfileViewModel : ObservableObject
{
    public GameProfileViewModel(GameProfile model)
    {
        Model = model;
        _name = model.Name;
        _executable = model.Executable;
        _useBestPowerPlan = model.PowerPlan == PowerPlanChoice.BestPerformance;
        _disableNotifications = model.DisableNotifications;
        _suspendList = string.Join(", ", model.SuspendProcesses);
        _closeList = string.Join(", ", model.CloseProcesses);
    }

    public GameProfile Model { get; }

    [ObservableProperty] private string _name;
    [ObservableProperty] private string _executable;
    [ObservableProperty] private bool _useBestPowerPlan;
    [ObservableProperty] private bool _disableNotifications;
    [ObservableProperty] private string _suspendList;
    [ObservableProperty] private string _closeList;

    public bool IsDefault => Model.IsDefault;

    public void Commit()
    {
        Model.Name = Name.Trim();
        if (!Model.IsDefault)
        {
            Model.Executable = string.IsNullOrWhiteSpace(Executable) ? Model.Executable : GameProfileStore.NormalizeExecutable(Executable);
            Executable = Model.Executable;
        }

        Model.PowerPlan = UseBestPowerPlan ? PowerPlanChoice.BestPerformance : PowerPlanChoice.Keep;
        Model.DisableNotifications = DisableNotifications;
        Model.SuspendProcesses = Split(SuspendList);
        Model.CloseProcesses = Split(CloseList);
    }

    private static List<string> Split(string text) =>
        text.Split([',', ';', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(GameProfileStore.NormalizeExecutable)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
}

/// <summary>Mode Gaming : activation en un clic, profils par jeu, restauration automatique.</summary>
public sealed partial class GamingViewModel : ViewModelBase
{
    private readonly DispatcherTimer _watcher;

    public GamingViewModel(AppServices services)
        : base(services)
    {
        foreach (var p in services.Profiles)
        {
            Profiles.Add(new GameProfileViewModel(p));
        }

        SelectedProfile = Profiles.FirstOrDefault();
        _autoMode = services.Settings.AutoGameMode;

        // Surveillance légère (toutes les 5 s) : fin du jeu → restauration ; mode auto → activation.
        _watcher = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(5) };
        _watcher.Tick += async (_, _) => await WatchAsync();
        _watcher.Start();
        services.GameMode.StateChanged += (_, _) => System.Windows.Application.Current?.Dispatcher.BeginInvoke(RefreshState);
        RefreshState();
    }

    public ObservableCollection<GameProfileViewModel> Profiles { get; } = [];
    public ObservableCollection<DetectedGame> DetectedGames { get; } = [];
    public ObservableCollection<string> Log { get; } = [];

    [ObservableProperty] private GameProfileViewModel? _selectedProfile;
    [ObservableProperty] private bool _isActive;
    [ObservableProperty] private string _stateText = string.Empty;
    [ObservableProperty] private bool _autoMode;
    [ObservableProperty] private string _powerInfo = string.Empty;

    partial void OnAutoModeChanged(bool value)
    {
        Services.Settings.AutoGameMode = value;
        Services.Settings.Save();
    }

    protected override void OnActivated() => _ = DetectAsync();

    protected override void OnLanguageChanged() => RefreshState();

    private void RefreshState()
    {
        IsActive = Services.GameMode.IsActive;
        var session = Services.GameMode.Session;
        StateText = session is null
            ? T("gaming.state.off")
            : F("gaming.state.on", session.ProfileName, session.GameName ?? T("gaming.noGame"));
        var best = Services.Power.GetBestPerformancePlan();
        PowerInfo = best is null ? T("gaming.power.none") : F("gaming.power.available", Services.Power.GetPlans().First(p => p.Id == best).Name);
    }

    [RelayCommand]
    private async Task DetectAsync()
    {
        var games = await Task.Run(Services.GameMode.DetectRunningGames);
        DetectedGames.Clear();
        foreach (var g in games)
        {
            DetectedGames.Add(g);
        }
    }

    [RelayCommand]
    private async Task ToggleAsync()
    {
        if (Services.GameMode.IsActive)
        {
            Deactivate();
            return;
        }

        await RunBusyAsync(async () =>
        {
            await DetectAsync();
            var game = DetectedGames.FirstOrDefault();
            await ActivateAsync(game);
        });
    }

    private async Task ActivateAsync(DetectedGame? game)
    {
        var profile = GameProfileStore.Resolve(Services.Profiles, game is null ? null : game.Name + ".exe");
        IReadOnlyList<Core.Processes.ProcessEntry> processes = [];
        if (profile.SuspendProcesses.Count > 0 || profile.CloseProcesses.Count > 0)
        {
            await Services.ProcessLock.WaitAsync();
            try
            {
                var total = Services.Memory.GetSnapshot().TotalBytes;
                processes = await Task.Run(() => Services.Processes.Sample(new Dictionary<int, double>(), total));
            }
            finally
            {
                Services.ProcessLock.Release();
            }
        }

        var log = await Task.Run(() => Services.GameMode.Activate(profile, game, processes));
        Log.Clear();
        foreach (var line in log)
        {
            Log.Add(line);
        }

        if (log.Count == 0)
        {
            Log.Add(T("gaming.log.nothing"));
        }
    }

    private void Deactivate()
    {
        var log = Services.GameMode.Deactivate();
        Log.Clear();
        foreach (var line in log)
        {
            Log.Add(line);
        }

        Log.Add(T("gaming.log.restored"));
    }

    private bool _watching;

    private async Task WatchAsync()
    {
        if (_watching)
        {
            return;
        }

        _watching = true;
        try
        {
            if (Services.GameMode.IsActive && Services.GameMode.HasTrackedGameExited())
            {
                Deactivate();
            }
            else if (!Services.GameMode.IsActive && AutoMode)
            {
                var games = await Task.Run(Services.GameMode.DetectRunningGames);
                if (games.Count > 0)
                {
                    await ActivateAsync(games[0]);
                }
            }
        }
        finally
        {
            _watching = false;
        }
    }

    [RelayCommand]
    private void AddProfile()
    {
        var game = DetectedGames.FirstOrDefault();
        var model = new GameProfile
        {
            Name = game?.Name ?? T("gaming.newProfile"),
            Executable = game is null ? "game.exe" : game.Name + ".exe",
        };
        Services.Profiles.Add(model);
        var vm = new GameProfileViewModel(model);
        Profiles.Add(vm);
        SelectedProfile = vm;
        Save();
    }

    [RelayCommand]
    private void DeleteProfile()
    {
        if (SelectedProfile is null || SelectedProfile.IsDefault)
        {
            return;
        }

        if (!Services.Dialogs.Confirm(T("gaming.delete.title"), F("gaming.delete.message", SelectedProfile.Name)))
        {
            return;
        }

        Services.Profiles.Remove(SelectedProfile.Model);
        Profiles.Remove(SelectedProfile);
        SelectedProfile = Profiles.FirstOrDefault();
        Save();
    }

    [RelayCommand]
    private void SaveProfile()
    {
        SelectedProfile?.Commit();
        Save();
        StatusMessage = T("gaming.saved");
    }

    private void Save() => Services.ProfileStore.Save(Services.Profiles);
}

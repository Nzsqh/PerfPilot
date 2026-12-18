using CommunityToolkit.Mvvm.ComponentModel;
using PerfPilot.App.Services;

namespace PerfPilot.App.ViewModels;

/// <summary>Base des pages : chaque page est "activée" quand elle est affichée, pour ne rien calculer en arrière-plan inutilement.</summary>
public abstract partial class ViewModelBase : ObservableObject
{
    protected ViewModelBase(AppServices services)
    {
        Services = services;
        services.Localizer.LanguageChanged += (_, _) => OnLanguageChanged();
    }

    protected AppServices Services { get; }

    [ObservableProperty]
    private bool _isBusy;

    [ObservableProperty]
    private string? _statusMessage;

    public bool IsActive { get; private set; }

    protected string T(string key) => Services.T(key);

    protected string F(string key, params object[] args) => Services.F(key, args);

    public void Activate()
    {
        IsActive = true;
        OnActivated();
    }

    public void Deactivate()
    {
        IsActive = false;
        OnDeactivated();
    }

    protected virtual void OnActivated()
    {
    }

    protected virtual void OnDeactivated()
    {
    }

    protected virtual void OnLanguageChanged()
    {
    }

    /// <summary>Exécute un travail lourd hors du thread de l'interface.</summary>
    protected async Task RunBusyAsync(Func<Task> work)
    {
        if (IsBusy)
        {
            return;
        }

        IsBusy = true;
        try
        {
            await work();
        }
        finally
        {
            IsBusy = false;
        }
    }
}

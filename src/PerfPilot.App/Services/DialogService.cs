using System.Windows;
using PerfPilot.App.Views;

namespace PerfPilot.App.Services;

public sealed class DialogService
{
    // Demande une confirmation. "details" : liste des modifications qui seront appliquées.
    public bool Confirm(string title, string message, IEnumerable<string>? details = null, bool danger = false)
    {
        var dialog = new ConfirmDialog(title, message, details?.ToList() ?? [], danger, showCancel: true)
        {
            Owner = Application.Current?.MainWindow,
        };
        return dialog.ShowDialog() == true;
    }

    public void Info(string title, string message, IEnumerable<string>? details = null)
    {
        var dialog = new ConfirmDialog(title, message, details?.ToList() ?? [], danger: false, showCancel: false)
        {
            Owner = Application.Current?.MainWindow,
        };
        dialog.ShowDialog();
    }
}

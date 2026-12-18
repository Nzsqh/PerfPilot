using System.Diagnostics;
using System.Security.Principal;

namespace PerfPilot.Core.Common;

/// <summary>
/// L'application démarre sans droits administrateur (asInvoker). Les droits ne sont demandés
/// que lorsque l'utilisateur lance une fonction qui en a besoin.
/// </summary>
public static class AdminHelper
{
    private static bool? _isElevated;

    public static bool IsElevated
    {
        get
        {
            if (_isElevated is null)
            {
                using var identity = WindowsIdentity.GetCurrent();
                _isElevated = new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
            }

            return _isElevated.Value;
        }
    }

    /// <summary>Relance l'application avec élévation (fenêtre UAC). Retourne false si l'utilisateur refuse.</summary>
    public static bool TryRestartElevated(string? arguments = null)
    {
        var exe = Environment.ProcessPath;
        if (exe is null)
        {
            return false;
        }

        try
        {
            Process.Start(new ProcessStartInfo(exe)
            {
                UseShellExecute = true,
                Verb = "runas",
                Arguments = arguments ?? string.Empty,
            });
            return true;
        }
        catch (System.ComponentModel.Win32Exception)
        {
            // ERROR_CANCELLED : l'utilisateur a refusé l'élévation.
            return false;
        }
    }
}

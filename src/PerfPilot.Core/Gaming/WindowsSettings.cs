using Microsoft.Win32;
using PerfPilot.Core.Native;
using PerfPilot.Core.Safety;

namespace PerfPilot.Core.Gaming;

/// <summary>
/// Réglages utilisateur Windows modifiés par l'application. Uniquement des valeurs
/// documentées, dans HKEY_CURRENT_USER, toutes sauvegardées et réversibles.
/// </summary>
public static class WindowsSettings
{
    private const string PushNotificationsKey = @"Software\Microsoft\Windows\CurrentVersion\PushNotifications";
    private const string GameBarKey = @"Software\Microsoft\GameBar";

    public static bool AreToastsEnabled()
    {
        using var key = Registry.CurrentUser.OpenSubKey(PushNotificationsKey);
        return key?.GetValue("ToastEnabled") is not int v || v != 0;
    }

    /// <summary>Active/désactive les notifications (bannières). Retourne la sauvegarde de l'état précédent.</summary>
    public static Dictionary<string, string?> SetToastsEnabled(bool enabled)
    {
        var backup = RegistryBackup.Capture(RegistryHive.CurrentUser, PushNotificationsKey, "ToastEnabled");
        using var key = Registry.CurrentUser.CreateSubKey(PushNotificationsKey, writable: true);
        key.SetValue("ToastEnabled", enabled ? 1 : 0, RegistryValueKind.DWord);
        BroadcastSettingChange();
        return backup;
    }

    /// <summary>Active le Mode Jeu natif de Windows. Retourne la sauvegarde de l'état précédent.</summary>
    public static Dictionary<string, string?> EnableWindowsGameMode()
    {
        var backup = RegistryBackup.Capture(RegistryHive.CurrentUser, GameBarKey, "AutoGameModeEnabled");
        using var key = Registry.CurrentUser.CreateSubKey(GameBarKey, writable: true);
        key.SetValue("AutoGameModeEnabled", 1, RegistryValueKind.DWord);
        return backup;
    }

    private static void BroadcastSettingChange()
    {
        NativeMethods.SendMessageTimeout(NativeMethods.HWND_BROADCAST, NativeMethods.WM_SETTINGCHANGE, IntPtr.Zero, "Policy", NativeMethods.SMTO_ABORTIFHUNG, 200, out _);
    }
}

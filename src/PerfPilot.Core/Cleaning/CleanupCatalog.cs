namespace PerfPilot.Core.Cleaning;

/// <summary>
/// Liste des emplacements nettoyables. Chaque entrée ne contient que des fichiers
/// régénérables ou sans utilité pour le fonctionnement du PC. Les données de navigation
/// (historique, cookies, mots de passe) ne sont JAMAIS touchées : seul le cache l'est.
/// </summary>
public static class CleanupCatalog
{
    private static string Local => Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
    private static string Roaming => Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
    private static string ProgramData => Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);
    private static string WindowsDir => Environment.GetFolderPath(Environment.SpecialFolder.Windows);
    private static string LocalLow => Path.Combine(Path.GetDirectoryName(Local) ?? Local, "LocalLow");

    public static IReadOnlyList<CleanupTarget> All { get; } = Build();

    private static List<CleanupTarget> Build() =>
    [
        new()
        {
            Id = "user-temp",
            Category = CleanupCategory.UserTemp,
            NameKey = "clean.userTemp",
            DescriptionKey = "clean.userTemp.desc",
            MinAge = TimeSpan.FromHours(24),
            RootsProvider = () => [Path.GetTempPath()],
        },
        new()
        {
            Id = "windows-temp",
            Category = CleanupCategory.WindowsTemp,
            NameKey = "clean.windowsTemp",
            DescriptionKey = "clean.windowsTemp.desc",
            RequiresAdmin = true,
            MinAge = TimeSpan.FromHours(24),
            RootsProvider = () => [Path.Combine(WindowsDir, "Temp")],
        },
        new()
        {
            Id = "error-reports",
            Category = CleanupCategory.ErrorReports,
            NameKey = "clean.wer",
            DescriptionKey = "clean.wer.desc",
            RequiresAdmin = true,
            RootsProvider = () =>
            [
                Path.Combine(ProgramData, @"Microsoft\Windows\WER\ReportArchive"),
                Path.Combine(ProgramData, @"Microsoft\Windows\WER\ReportQueue"),
                Path.Combine(ProgramData, @"Microsoft\Windows\WER\Temp"),
                Path.Combine(Local, @"Microsoft\Windows\WER\ReportArchive"),
                Path.Combine(Local, @"Microsoft\Windows\WER\ReportQueue"),
            ],
        },
        new()
        {
            Id = "crash-dumps-user",
            Category = CleanupCategory.LogFiles,
            NameKey = "clean.crashDumps",
            DescriptionKey = "clean.crashDumps.desc",
            Patterns = ["*.dmp"],
            RootsProvider = () => [Path.Combine(Local, "CrashDumps")],
        },
        new()
        {
            Id = "windows-logs",
            Category = CleanupCategory.LogFiles,
            NameKey = "clean.windowsLogs",
            DescriptionKey = "clean.windowsLogs.desc",
            RequiresAdmin = true,
            MinAge = TimeSpan.FromDays(7),
            Patterns = ["*.log", "*.cab", "*.etl"],
            Recursive = false,
            DeleteEmptyDirectories = false,
            RootsProvider = () =>
            [
                Path.Combine(WindowsDir, @"Logs\CBS"),
                Path.Combine(WindowsDir, @"Logs\DISM"),
                Path.Combine(WindowsDir, @"Logs\MoSetup"),
                Path.Combine(WindowsDir, @"Logs\WindowsUpdate"),
            ],
        },
        new()
        {
            Id = "thumbnail-cache",
            Category = CleanupCategory.Residual,
            NameKey = "clean.thumbnails",
            DescriptionKey = "clean.thumbnails.desc",
            Patterns = ["thumbcache_*.db"],
            Recursive = false,
            DeleteEmptyDirectories = false,
            RootsProvider = () => [Path.Combine(Local, @"Microsoft\Windows\Explorer")],
        },
        new()
        {
            Id = "inet-cache",
            Category = CleanupCategory.Residual,
            NameKey = "clean.inetCache",
            DescriptionKey = "clean.inetCache.desc",
            RootsProvider = () => [Path.Combine(Local, @"Microsoft\Windows\INetCache\IE")],
        },
        new()
        {
            Id = "recycle-bin",
            Category = CleanupCategory.RecycleBin,
            NameKey = "clean.recycleBin",
            DescriptionKey = "clean.recycleBin.desc",
            WarningKey = "clean.recycleBin.warning",
            RootsProvider = () => [],
        },
        new()
        {
            Id = "browser-chromium",
            Category = CleanupCategory.BrowserCache,
            NameKey = "clean.browserChromium",
            DescriptionKey = "clean.browser.desc",
            OptIn = true,
            BlockingProcesses = ["chrome", "msedge", "brave", "vivaldi"],
            RootsProvider = ChromiumCacheRoots,
        },
        new()
        {
            Id = "browser-firefox",
            Category = CleanupCategory.BrowserCache,
            NameKey = "clean.browserFirefox",
            DescriptionKey = "clean.browser.desc",
            OptIn = true,
            BlockingProcesses = ["firefox"],
            RootsProvider = FirefoxCacheRoots,
        },
        new()
        {
            Id = "browser-opera",
            Category = CleanupCategory.BrowserCache,
            NameKey = "clean.browserOpera",
            DescriptionKey = "clean.browser.desc",
            OptIn = true,
            BlockingProcesses = ["opera"],
            RootsProvider = () =>
            [
                Path.Combine(Local, @"Opera Software\Opera Stable\Cache"),
                Path.Combine(Local, @"Opera Software\Opera GX Stable\Cache"),
                Path.Combine(Roaming, @"Opera Software\Opera Stable\Cache"),
                Path.Combine(Roaming, @"Opera Software\Opera GX Stable\Cache"),
            ],
        },
        new()
        {
            Id = "shader-cache",
            Category = CleanupCategory.ShaderCache,
            NameKey = "clean.shaders",
            DescriptionKey = "clean.shaders.desc",
            WarningKey = "clean.shaders.warning",
            OptIn = true,
            RootsProvider = () =>
            [
                Path.Combine(Local, "D3DSCache"),
                Path.Combine(Local, @"NVIDIA\DXCache"),
                Path.Combine(Local, @"NVIDIA\GLCache"),
                Path.Combine(LocalLow, @"NVIDIA\PerDriverVersion\DXCache"),
                Path.Combine(Local, @"AMD\DxCache"),
                Path.Combine(Local, @"AMD\DxcCache"),
                Path.Combine(Local, @"AMD\GLCache"),
                Path.Combine(Local, @"AMD\VkCache"),
                Path.Combine(Local, @"Intel\ShaderCache"),
            ],
        },
    ];

    private static IEnumerable<string> ChromiumCacheRoots()
    {
        string[] userDataDirs =
        [
            Path.Combine(Local, @"Google\Chrome\User Data"),
            Path.Combine(Local, @"Microsoft\Edge\User Data"),
            Path.Combine(Local, @"BraveSoftware\Brave-Browser\User Data"),
            Path.Combine(Local, @"Vivaldi\User Data"),
        ];

        foreach (var userData in userDataDirs.Where(Directory.Exists))
        {
            IEnumerable<string> profiles;
            try
            {
                profiles = Directory.EnumerateDirectories(userData)
                    .Where(p => Path.GetFileName(p) is "Default" or "Guest Profile" || Path.GetFileName(p).StartsWith("Profile ", StringComparison.Ordinal))
                    .ToList();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                continue;
            }

            foreach (var profile in profiles)
            {
                // Uniquement des caches : jamais "Cookies", "History", "Login Data", etc.
                yield return Path.Combine(profile, @"Cache\Cache_Data");
                yield return Path.Combine(profile, "Code Cache");
                yield return Path.Combine(profile, "GPUCache");
            }
        }
    }

    private static IEnumerable<string> FirefoxCacheRoots()
    {
        var profilesDir = Path.Combine(Local, @"Mozilla\Firefox\Profiles");
        if (!Directory.Exists(profilesDir))
        {
            return [];
        }

        try
        {
            return Directory.EnumerateDirectories(profilesDir).Select(p => Path.Combine(p, "cache2")).ToList();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }
}

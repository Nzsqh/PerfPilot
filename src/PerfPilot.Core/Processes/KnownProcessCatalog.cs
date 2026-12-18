namespace PerfPilot.Core.Processes;

/// <summary>
/// Connaissances de référence. Un nom seul ne suffit jamais : chaque règle est confirmée
/// par l'éditeur signataire et/ou l'emplacement du fichier (voir ProcessClassifier).
/// </summary>
public static class KnownProcessCatalog
{
    /// <summary>Processus noyau sans fichier image accessible (PID 0, 4, etc.).</summary>
    public static readonly HashSet<string> KernelPseudoProcesses = new(StringComparer.OrdinalIgnoreCase)
    {
        "Idle", "System", "Registry", "Memory Compression", "Secure System", "vmmem", "vmmemWSL",
    };

    /// <summary>Noms des composants essentiels de Windows (attendus dans le dossier système, signés Microsoft).</summary>
    public static readonly HashSet<string> WindowsCoreNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "smss", "csrss", "wininit", "winlogon", "services", "lsass", "lsaiso", "svchost", "dwm", "explorer",
        "fontdrvhost", "sihost", "taskhostw", "ctfmon", "conhost", "RuntimeBroker", "dllhost", "spoolsv",
        "audiodg", "SearchHost", "StartMenuExperienceHost", "ShellExperienceHost", "TextInputHost",
        "SecurityHealthService", "SecurityHealthSystray", "WmiPrvSE", "dasHost", "LogonUI", "userinit",
        "SgrmBroker", "wlanext", "WUDFHost", "NisSrv", "MsMpEng", "MpDefenderCoreService", "smartscreen",
        "ApplicationFrameHost", "SystemSettings", "LockApp", "backgroundTaskHost", "CompPkgSrv", "Widgets",
    };

    /// <summary>Éditeurs de pilotes et composants matériels critiques (protégés par défaut).</summary>
    public static readonly string[] CriticalHardwareVendors =
    [
        "NVIDIA", "Advanced Micro Devices", "AMD ", "Intel", "Realtek", "Dolby", "Waves Audio", "Conexant",
        "Synaptics", "Qualcomm", "MediaTek", "Rivet Networks", "Killer Networking", "Creative Technology",
        "ELAN Microelectronics", "Broadcom", "Marvell", "Nahimic", "A-Volute",
    ];

    /// <summary>Logiciels de périphériques (non critiques : les fermer désactive seulement leurs fonctions).</summary>
    public static readonly string[] PeripheralVendors =
    [
        "Logitech", "Razer", "Corsair", "SteelSeries", "HyperX", "ASUSTeK", "Micro-Star", "MSI", "GIGA-BYTE",
        "Elgato", "Wooting", "Glorious", "Roccat", "Turtle Beach", "NZXT", "Lian Li", "Cooler Master",
    ];

    /// <summary>Éditeurs d'antivirus / sécurité (toujours protégés).</summary>
    public static readonly string[] SecurityVendors =
    [
        "AVAST", "AVG Technologies", "ESET", "Kaspersky", "Bitdefender", "Gen Digital", "NortonLifeLock",
        "Symantec", "McAfee", "Malwarebytes", "Sophos", "Trend Micro", "F-Secure", "WithSecure", "Avira",
        "Panda Security", "G DATA", "Emsisoft", "Webroot", "CrowdStrike", "SentinelOne", "Check Point",
    ];

    /// <summary>Anti-triche : nom attendu + éditeur attendu.</summary>
    public static readonly (string Name, string Vendor)[] AntiCheat =
    [
        ("vgc", "Riot Games"), ("vgtray", "Riot Games"), ("vgm", "Riot Games"),
        ("EasyAntiCheat", "Epic Games"), ("EasyAntiCheat_EOS", "Epic Games"), ("EasyAntiCheat_Setup", "Epic Games"),
        ("BEService", "BattlEye"), ("BEService_x64", "BattlEye"),
        ("FACEIT", "FACEIT"), ("faceitservice", "FACEIT"), ("FaceitAC", "FACEIT"),
        ("EAAntiCheat.GameService", "Electronic Arts"), ("EAAntiCheat.GameServiceLauncher", "Electronic Arts"),
        ("PnkBstrA", "Even Balance"), ("PnkBstrB", "Even Balance"),
        ("mhyprot2", "miHoYo"), ("HoYoKProtect", "COGNOSPHERE"),
        ("GameGuard", "INCA Internet"), ("xigncode", "Wellbia"), ("nProtect", "INCA Internet"),
    ];

    /// <summary>Launchers de jeux : nom attendu + éditeur attendu.</summary>
    public static readonly (string Name, string Vendor)[] GameLaunchers =
    [
        ("steam", "Valve"), ("steamwebhelper", "Valve"), ("steamservice", "Valve"), ("GameOverlayUI", "Valve"),
        ("EpicGamesLauncher", "Epic Games"), ("EpicWebHelper", "Epic Games"),
        ("Battle.net", "Blizzard"), ("Agent", "Blizzard"),
        ("RiotClientServices", "Riot Games"), ("RiotClientUx", "Riot Games"), ("RiotClientCrashHandler", "Riot Games"),
        ("EADesktop", "Electronic Arts"), ("EABackgroundService", "Electronic Arts"), ("EALocalHostSvc", "Electronic Arts"),
        ("UbisoftConnect", "Ubisoft"), ("upc", "Ubisoft"), ("UplayWebCore", "Ubisoft"),
        ("GalaxyClient", "GOG"), ("GalaxyClientService", "GOG"),
        ("XboxPcApp", "Microsoft"), ("GamingServices", "Microsoft"), ("GamingServicesNet", "Microsoft"),
        ("RockstarService", "Rockstar Games"), ("Launcher", "Rockstar Games"),
        ("Overwolf", "Overwolf"),
    ];

    /// <summary>Fragments de chemin typiques des dossiers d'installation de jeux.</summary>
    public static readonly string[] GameInstallPathMarkers =
    [
        @"\steamapps\common\", @"\Epic Games\", @"\Riot Games\", @"\XboxGames\", @"\GOG Galaxy\Games\",
        @"\GOG Games\", @"\Ubisoft Game Launcher\games\", @"\EA Games\", @"\Electronic Arts\",
        @"\Battle.net\", @"\Blizzard Entertainment\", @"\Rockstar Games\",
    ];

    /// <summary>Exécutables d'installation de jeux qui ne sont pas des jeux (évite les faux positifs).</summary>
    public static readonly HashSet<string> NotGamesInGameFolders = new(StringComparer.OrdinalIgnoreCase)
    {
        "UnityCrashHandler64", "UnityCrashHandler32", "CrashReportClient", "CrashReporter", "UE4PrereqSetup_x64",
        "vc_redist.x64", "dxsetup", "EasyAntiCheat_Setup", "Launcher", "RiotClientServices",
    };

    /// <summary>
    /// Processus facultatifs connus : utilitaires d'arrière-plan qu'on peut fermer sans risque
    /// (mises à jour automatiques, assistants...). Nom + éditeur attendus.
    /// </summary>
    public static readonly (string Name, string Vendor, string UsefulnessKey)[] KnownOptional =
    [
        ("AdobeARM", "Adobe", "use.updater"), ("AdobeUpdateService", "Adobe", "use.updater"),
        ("Adobe Desktop Service", "Adobe", "use.cloudSync"), ("CCXProcess", "Adobe", "use.cloudSync"),
        ("CoreSync", "Adobe", "use.cloudSync"), ("AdobeIPCBroker", "Adobe", "use.helper"),
        ("GoogleUpdate", "Google", "use.updater"), ("GoogleCrashHandler", "Google", "use.crashReporter"),
        ("GoogleCrashHandler64", "Google", "use.crashReporter"),
        ("jusched", "Oracle", "use.updater"), ("jucheck", "Oracle", "use.updater"),
        ("iTunesHelper", "Apple", "use.helper"), ("AppleMobileDeviceService", "Apple", "use.helper"),
        ("Spotify", "Spotify", "use.music"), ("SpotifyWebHelper", "Spotify", "use.helper"),
        ("OneDrive", "Microsoft", "use.cloudSync"), ("Teams", "Microsoft", "use.chat"), ("ms-teams", "Microsoft", "use.chat"),
        ("Skype", "Skype", "use.chat"), ("Dropbox", "Dropbox", "use.cloudSync"),
        ("CCleaner64", "Piriform", "use.helper"), ("CCleaner", "Piriform", "use.helper"),
        ("EpicOnlineServicesUserHelper", "Epic Games", "use.helper"),
        ("PhoneExperienceHost", "Microsoft", "use.phoneLink"), ("YourPhone", "Microsoft", "use.phoneLink"),
        ("Cortana", "Microsoft", "use.assistant"),
    ];
}

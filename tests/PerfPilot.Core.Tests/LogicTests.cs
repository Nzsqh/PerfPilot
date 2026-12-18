using PerfPilot.Core.Common;
using PerfPilot.Core.Diagnostics;
using PerfPilot.Core.Gaming;
using PerfPilot.Core.Localization;
using PerfPilot.Core.Monitoring;
using PerfPilot.Core.Startup;

namespace PerfPilot.Core.Tests;

public class ByteSizeTests
{
    [Theory]
    [InlineData(0, "0 o")]
    [InlineData(512, "512 o")]
    [InlineData(1536, "1,5 Ko")]
    [InlineData(10L * 1024 * 1024, "10 Mo")]
    [InlineData(3L * 1024 * 1024 * 1024, "3 Go")]
    public void Format_French(long bytes, string expected) => Assert.Equal(expected, ByteSize.Format(bytes, "fr"));

    [Fact]
    public void Format_English() => Assert.Equal("1.5 KB", ByteSize.Format(1536, "en"));
}

public class GpuCounterParserTests
{
    [Fact]
    public void TryParse_ExtractsPidAndEngine()
    {
        Assert.True(GpuCounterParser.TryParse("pid_4321_luid_0x00000000_0x0000C1F2_phys_0_eng_0_engtype_3D", out var pid, out var type));
        Assert.Equal(4321, pid);
        Assert.Equal("3D", type);
        Assert.False(GpuCounterParser.TryParse("garbage", out _, out _));
    }

    [Fact]
    public void ComputeTotal_UsesBusiestEngineType()
    {
        var samples = new List<(string, double)>
        {
            ("pid_1_luid_0x0_0x1_phys_0_eng_0_engtype_3D", 30),
            ("pid_2_luid_0x0_0x1_phys_0_eng_0_engtype_3D", 25),
            ("pid_2_luid_0x0_0x1_phys_0_eng_4_engtype_VideoDecode", 40),
        };
        Assert.Equal(55, GpuCounterParser.ComputeTotal(samples), 3);

        var perProcess = GpuCounterParser.ComputePerProcess(samples);
        Assert.Equal(30, perProcess[1], 3);
        Assert.Equal(40, perProcess[2], 3);
    }

    [Fact]
    public void ComputeTotal_IsClampedTo100() =>
        Assert.Equal(100, GpuCounterParser.ComputeTotal([("pid_1_x_engtype_3D", 80), ("pid_2_x_engtype_3D", 70)]));
}

public class StartupParserTests
{
    [Theory]
    [InlineData("\"C:\\Program Files\\App\\app.exe\" --minimized", @"C:\Program Files\App\app.exe")]
    [InlineData(@"C:\Program Files\App\app.exe /background", @"C:\Program Files\App\app.exe")]
    [InlineData(@"C:\Tools\tool.exe", @"C:\Tools\tool.exe")]
    [InlineData(@"rundll32.exe shell32.dll,Control_RunDLL", "rundll32.exe")]
    public void ExtractExecutable(string command, string expected) =>
        Assert.Equal(expected, StartupCommandParser.ExtractExecutable(command));

    [Fact]
    public void ExtractExecutable_ExpandsEnvironmentVariables()
    {
        var result = StartupCommandParser.ExtractExecutable(@"%SystemRoot%\System32\cmd.exe /c echo");
        Assert.Equal(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), @"System32\cmd.exe"), result, ignoreCase: true);
    }

    [Fact]
    public void ApprovedValue_RoundTrip()
    {
        Assert.True(StartupCommandParser.IsEnabled(null));
        Assert.True(StartupCommandParser.IsEnabled([0x02, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0]));
        Assert.True(StartupCommandParser.IsEnabled([0x06, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0]));
        Assert.False(StartupCommandParser.IsEnabled([0x03, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0]));
        Assert.False(StartupCommandParser.IsEnabled([0x07, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0]));

        var disabled = StartupCommandParser.BuildApprovedValue(false, DateTime.UtcNow);
        Assert.Equal(12, disabled.Length);
        Assert.False(StartupCommandParser.IsEnabled(disabled));
        Assert.True(StartupCommandParser.IsEnabled(StartupCommandParser.BuildApprovedValue(true, DateTime.UtcNow)));
    }
}

public class MemoryRelevanceTests
{
    private static MemorySnapshot Snapshot(long total, long free, long standby) =>
        new(total, free + standby, total - free - standby, standby, standby, 0, free, 0, 0, 0);

    [Fact]
    public void Purge_NotRelevant_WhenFreeMemoryIsSufficient() =>
        Assert.False(MemoryService.IsStandbyPurgeRelevant(Snapshot(16_000, 4_000, 6_000)));

    [Fact]
    public void Purge_Relevant_OnlyWhenFreeIsExhaustedAndStandbyIsLarge()
    {
        Assert.True(MemoryService.IsStandbyPurgeRelevant(Snapshot(16_000, 200, 6_000)));
        Assert.False(MemoryService.IsStandbyPurgeRelevant(Snapshot(16_000, 200, 1_000)));
    }
}

public class RecommendationEngineTests
{
    private static SystemInfo Healthy() => new()
    {
        Cpu = new CpuInfo("CPU", 8, 16, 4000),
        Gpus = [new GpuInfo("NVIDIA GeForce RTX 4070", "32.0.15.6094", DateTime.Now.AddMonths(-2), 12L << 30)],
        MemoryModules = [new MemoryModuleInfo(16L << 30, 6000, 6000, "X"), new MemoryModuleInfo(16L << 30, 6000, 6000, "X")],
        TotalMemoryBytes = 32L << 30,
        Disks = [new PhysicalDiskInfo("NVMe", DiskMediaKind.NvmeSsd, DiskHealth.Healthy, 1L << 40, 40, 3, true)],
        Volumes = [new VolumeInfo(@"C:\", "", 1000, 500)],
        Temperatures = [],
        WindowsName = "Windows 11 Pro",
        WindowsVersion = "24H2",
        WindowsBuild = 26100,
        Uptime = TimeSpan.FromHours(5),
        ActivePowerPlan = PowerPlanService.Balanced,
        GameModeEnabled = true,
        EnabledStartupCount = 5,
    };

    [Fact]
    public void HealthySystem_HasNoRecommendation() =>
        Assert.Empty(RecommendationEngine.Analyze(Healthy(), DateTime.Now));

    [Fact]
    public void DetectsLowDiskSpace() =>
        Assert.Contains(RecommendationEngine.Analyze(Healthy() with { Volumes = [new VolumeInfo(@"C:\", "", 1000, 30)] }, DateTime.Now),
            r => r.TitleKey == "rec.diskFull" && r.Severity == RecommendationSeverity.Critical);

    [Fact]
    public void DetectsXmpDisabled_WithMeasuredValues()
    {
        var info = Healthy() with { MemoryModules = [new MemoryModuleInfo(16L << 30, 6000, 4800, "X"), new MemoryModuleInfo(16L << 30, 6000, 4800, "X")] };
        var rec = Assert.Single(RecommendationEngine.Analyze(info, DateTime.Now));
        Assert.Equal("rec.ramXmp", rec.TitleKey);
        Assert.Equal(4800, rec.DetailArgs[0]);
        Assert.Equal(6000, rec.DetailArgs[1]);
    }

    [Fact]
    public void DetectsPowerSaverOnAcPowerOnly()
    {
        var info = Healthy() with { ActivePowerPlan = PowerPlanService.PowerSaver };
        Assert.Contains(RecommendationEngine.Analyze(info, DateTime.Now), r => r.Id == "power-saver");
        Assert.DoesNotContain(RecommendationEngine.Analyze(info with { OnBattery = true }, DateTime.Now), r => r.Id == "power-saver");
    }

    [Fact]
    public void DetectsOldDriver_LongUptime_HddSystem_AndUnhealthyDisk()
    {
        var info = Healthy() with
        {
            Gpus = [new GpuInfo("NVIDIA GeForce GTX 1060", "1", DateTime.Now.AddYears(-2), null)],
            Uptime = TimeSpan.FromDays(12),
            Disks = [new PhysicalDiskInfo("HDD", DiskMediaKind.Hdd, DiskHealth.Warning, 1L << 40, null, null, true)],
        };
        var ids = RecommendationEngine.Analyze(info, DateTime.Now).Select(r => r.TitleKey).ToList();
        Assert.Contains("rec.gpuDriverOld", ids);
        Assert.Contains("rec.uptime", ids);
        Assert.Contains("rec.systemHdd", ids);
        Assert.Contains("rec.diskHealth", ids);
    }

    [Fact]
    public void ResultsAreSortedBySeverity()
    {
        var info = Healthy() with { Uptime = TimeSpan.FromDays(10), Volumes = [new VolumeInfo(@"C:\", "", 1000, 10)] };
        var list = RecommendationEngine.Analyze(info, DateTime.Now);
        Assert.Equal(RecommendationSeverity.Critical, list[0].Severity);
    }

    [Theory]
    [InlineData("Windows 10 Pro", 26100, "Windows 11 Pro")]
    [InlineData("Windows 10 Pro", 19045, "Windows 10 Pro")]
    public void NormalizeProductName(string product, int build, string expected) =>
        Assert.Equal(expected, DiagnosticsService.NormalizeProductName(product, build));
}

public class LocalizationTests
{
    [Fact]
    public void AllLanguages_HaveTheSameKeys()
    {
        var localizer = new Localizer();
        var fr = localizer.Keys("fr").ToHashSet();
        var en = localizer.Keys("en").ToHashSet();
        Assert.NotEmpty(fr);
        Assert.Empty(fr.Except(en));
        Assert.Empty(en.Except(fr));
    }

    [Fact]
    public void SwitchingLanguage_ChangesTexts()
    {
        var localizer = new Localizer();
        localizer.SetLanguage("fr");
        Assert.Equal("Tableau de bord", localizer["nav.dashboard"]);
        localizer.SetLanguage("en");
        Assert.Equal("Dashboard", localizer["nav.dashboard"]);
        Assert.Equal("[missing.key]", localizer["missing.key"]);
    }

    [Fact]
    public void Format_InsertsArguments()
    {
        var localizer = new Localizer();
        localizer.SetLanguage("en");
        Assert.Equal("Startup disabled: Spotify", localizer.Format("startup.history.disabled", "Spotify"));
    }
}

public class GameProfileTests
{
    [Theory]
    [InlineData("cs2", "cs2.exe")]
    [InlineData("  Valorant.exe ", "Valorant.exe")]
    [InlineData(@"C:\Games\x\game.EXE", "game.EXE")]
    public void NormalizeExecutable(string input, string expected) =>
        Assert.Equal(expected, GameProfileStore.NormalizeExecutable(input));

    [Fact]
    public void Resolve_PrefersGameSpecificProfile()
    {
        var def = new GameProfile { Name = "Default" };
        var cs = new GameProfile { Name = "CS2", Executable = "cs2.exe" };
        Assert.Same(cs, GameProfileStore.Resolve([def, cs], "CS2.exe"));
        Assert.Same(def, GameProfileStore.Resolve([def, cs], "other.exe"));
        Assert.Same(def, GameProfileStore.Resolve([def, cs], null));
    }

    [Fact]
    public void Load_AlwaysContainsDefaultProfile()
    {
        using var tmp = new TempFolder();
        var store = new GameProfileStore(Path.Combine(tmp.Path, "profiles.json"));
        var profiles = store.Load();
        Assert.Contains(profiles, p => p.IsDefault);

        profiles.Add(new GameProfile { Name = "X", Executable = "x.exe", SuspendProcesses = ["Discord.exe"] });
        store.Save(profiles);
        var reloaded = store.Load();
        Assert.Equal(2, reloaded.Count);
        Assert.Equal("Discord.exe", reloaded.Single(p => !p.IsDefault).SuspendProcesses[0]);
    }
}

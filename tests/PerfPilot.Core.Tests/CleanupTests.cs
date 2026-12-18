using PerfPilot.Core.Cleaning;

namespace PerfPilot.Core.Tests;

public class PathGuardTests
{
    [Theory]
    [InlineData(@"C:\Temp\Root", @"C:\Temp\Root\a.txt", true)]
    [InlineData(@"C:\Temp\Root", @"C:\Temp\Root\sub\b.tmp", true)]
    [InlineData(@"C:\Temp\Root\", @"C:\Temp\Root\b.tmp", true)]
    [InlineData(@"C:\Temp\Root", @"C:\Temp\Root", false)]
    [InlineData(@"C:\Temp\Root", @"C:\Temp\Root2\a.txt", false)]
    [InlineData(@"C:\Temp\Root", @"C:\Temp\Root\..\Other\a.txt", false)]
    [InlineData(@"C:\Temp\Root", @"D:\Temp\Root\a.txt", false)]
    [InlineData(@"C:\Temp\Root", @"c:\temp\root\A.TXT", true)]
    public void IsInside_DetectsContainment(string root, string candidate, bool expected) =>
        Assert.Equal(expected, PathGuard.IsInside(root, candidate));

    [Theory]
    [InlineData(@"C:\")]
    [InlineData(@"D:\")]
    [InlineData("")]
    public void IsAcceptableRoot_RejectsDriveRoots(string root) =>
        Assert.False(PathGuard.IsAcceptableRoot(root));

    [Fact]
    public void IsAcceptableRoot_RejectsMajorSystemFolders()
    {
        Assert.False(PathGuard.IsAcceptableRoot(Environment.GetFolderPath(Environment.SpecialFolder.Windows)));
        Assert.False(PathGuard.IsAcceptableRoot(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)));
        Assert.False(PathGuard.IsAcceptableRoot(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles)));
    }

    [Fact]
    public void IsAcceptableRoot_AcceptsTempSubfolder() =>
        Assert.True(PathGuard.IsAcceptableRoot(Path.Combine(Path.GetTempPath(), "PerfPilotTests")));
}

public class CleanupEngineTests
{
    private sealed class FakeRecycleBin : RecycleBinService
    {
        public long Size { get; set; } = 5000;

        public override (long Size, long Count) Query() => (Size, Size > 0 ? 3 : 0);

        public override bool Empty()
        {
            Size = 0;
            return true;
        }
    }

    private static CleanupEngine CreateEngine(bool elevated = false, Func<string, bool>? running = null, FakeRecycleBin? bin = null) =>
        new(() => DateTime.UtcNow, () => elevated, running ?? (_ => false), bin ?? new FakeRecycleBin());

    private static CleanupTarget Target(string root, TimeSpan? minAge = null, bool admin = false, string[]? blocking = null, string[]? patterns = null) => new()
    {
        Id = "test",
        Category = CleanupCategory.UserTemp,
        NameKey = "n",
        DescriptionKey = "d",
        MinAge = minAge ?? TimeSpan.Zero,
        RequiresAdmin = admin,
        BlockingProcesses = blocking ?? [],
        Patterns = patterns ?? ["*"],
        RootsProvider = () => [root],
    };

    [Fact]
    public void Scan_ReportsSizeOfFiles()
    {
        using var tmp = new TempFolder();
        tmp.CreateFile("a.tmp", 1000);
        tmp.CreateFile(@"sub\b.tmp", 2500);

        var result = CreateEngine().Scan(Target(tmp.Path));

        Assert.Equal(ScanStatus.Ok, result.Status);
        Assert.Equal(2, result.FileCount);
        Assert.Equal(3500, result.TotalBytes);
    }

    [Fact]
    public void Scan_RespectsMinimumAge()
    {
        using var tmp = new TempFolder();
        tmp.CreateFile("old.tmp", 100, DateTime.UtcNow.AddDays(-3));
        tmp.CreateFile("recent.tmp", 100, DateTime.UtcNow.AddMinutes(-5));

        var result = CreateEngine().Scan(Target(tmp.Path, TimeSpan.FromHours(24)));

        Assert.Single(result.Files);
        Assert.EndsWith("old.tmp", result.Files[0].Path);
    }

    [Fact]
    public void Scan_AppliesPatterns()
    {
        using var tmp = new TempFolder();
        tmp.CreateFile("crash.dmp", 100);
        tmp.CreateFile("keep.txt", 100);

        var result = CreateEngine().Scan(Target(tmp.Path, patterns: ["*.dmp"]));

        Assert.Single(result.Files);
        Assert.EndsWith("crash.dmp", result.Files[0].Path);
    }

    [Fact]
    public void Scan_NeedsAdmin_WhenNotElevated()
    {
        using var tmp = new TempFolder();
        tmp.CreateFile("a.tmp");
        Assert.Equal(ScanStatus.NeedsAdmin, CreateEngine(elevated: false).Scan(Target(tmp.Path, admin: true)).Status);
        Assert.Equal(ScanStatus.Ok, CreateEngine(elevated: true).Scan(Target(tmp.Path, admin: true)).Status);
    }

    [Fact]
    public void Scan_IsBlocked_WhenBrowserRunning()
    {
        using var tmp = new TempFolder();
        tmp.CreateFile("a.tmp");
        var result = CreateEngine(running: p => p == "chrome").Scan(Target(tmp.Path, blocking: ["chrome"]));
        Assert.Equal(ScanStatus.BlockedByRunningProcess, result.Status);
        Assert.Equal("chrome", result.BlockingProcess);
    }

    [Fact]
    public void Scan_IgnoresMissingRoot()
    {
        var result = CreateEngine().Scan(Target(Path.Combine(Path.GetTempPath(), "does-not-exist-" + Guid.NewGuid())));
        Assert.Equal(ScanStatus.NothingFound, result.Status);
    }

    [Fact]
    public void Clean_DeletesFilesAndReportsFreedBytes()
    {
        using var tmp = new TempFolder();
        var a = tmp.CreateFile("a.tmp", 1000);
        var b = tmp.CreateFile(@"sub\deep\b.tmp", 3000);
        var engine = CreateEngine();
        var scan = engine.Scan(Target(tmp.Path));

        var run = engine.Clean(scan);

        Assert.Equal(2, run.DeletedFiles);
        Assert.Equal(4000, run.FreedBytes);
        Assert.False(File.Exists(a));
        Assert.False(File.Exists(b));
        Assert.False(Directory.Exists(Path.Combine(tmp.Path, "sub")));
        Assert.True(Directory.Exists(tmp.Path), "Le dossier racine ne doit jamais être supprimé.");
    }

    [Fact]
    public void Clean_SkipsLockedFiles()
    {
        using var tmp = new TempFolder();
        var locked = tmp.CreateFile("locked.tmp", 500);
        tmp.CreateFile("free.tmp", 700);
        var engine = CreateEngine();
        var scan = engine.Scan(Target(tmp.Path));

        CleanupRunResult run;
        using (new FileStream(locked, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            run = engine.Clean(scan);
        }

        Assert.Equal(1, run.DeletedFiles);
        Assert.Equal(700, run.FreedBytes);
        Assert.Equal(1, run.SkippedFiles);
        Assert.True(File.Exists(locked));
    }

    [Fact]
    public void Clean_RemovesReadOnlyFiles()
    {
        using var tmp = new TempFolder();
        var file = tmp.CreateFile("ro.tmp", 100);
        File.SetAttributes(file, FileAttributes.ReadOnly);
        var engine = CreateEngine();

        var run = engine.Clean(engine.Scan(Target(tmp.Path)));

        Assert.Equal(1, run.DeletedFiles);
        Assert.False(File.Exists(file));
    }

    [Fact]
    public void Clean_RefusesFileOutsideRoot()
    {
        using var tmp = new TempFolder();
        using var other = new TempFolder();
        var outside = other.CreateFile("victim.txt", 100);
        var target = Target(tmp.Path);
        var forged = new CleanupScanResult
        {
            Target = target,
            Status = ScanStatus.Ok,
            Files = [new CleanupFile(outside, 100, tmp.Path)],
            TotalBytes = 100,
        };

        var run = CreateEngine().Clean(forged);

        Assert.Equal(0, run.DeletedFiles);
        Assert.Equal(1, run.SkippedFiles);
        Assert.True(File.Exists(outside));
    }

    [Fact]
    public void Clean_DoesNothing_WhenBlockingProcessStartedAfterScan()
    {
        using var tmp = new TempFolder();
        var file = tmp.CreateFile("a.tmp");
        var running = false;
        var engine = CreateEngine(running: _ => running);
        var scan = engine.Scan(Target(tmp.Path, blocking: ["firefox"]));

        running = true;
        var run = engine.Clean(scan);

        Assert.Equal(0, run.DeletedFiles);
        Assert.True(File.Exists(file));
    }

    [Fact]
    public void Clean_DoesNotFollowJunctions()
    {
        using var tmp = new TempFolder();
        using var victim = new TempFolder();
        var precious = victim.CreateFile("precious.txt", 100);
        try
        {
            Directory.CreateSymbolicLink(Path.Combine(tmp.Path, "link"), victim.Path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Création de lien impossible sans le mode développeur : test non applicable.
            return;
        }

        var engine = CreateEngine();
        var scan = engine.Scan(Target(tmp.Path));
        engine.Clean(scan);

        Assert.True(File.Exists(precious));
    }

    [Fact]
    public void RecycleBin_UsesShellService()
    {
        var bin = new FakeRecycleBin { Size = 12345 };
        var engine = CreateEngine(bin: bin);
        var target = CleanupCatalog.All.Single(t => t.Category == CleanupCategory.RecycleBin);

        var scan = engine.Scan(target);
        Assert.Equal(12345, scan.TotalBytes);

        var run = engine.Clean(scan);
        Assert.Equal(12345, run.FreedBytes);
    }

    [Fact]
    public void Catalog_HasUniqueIds_AndOptInForBrowsersAndShaders()
    {
        Assert.Equal(CleanupCatalog.All.Count, CleanupCatalog.All.Select(t => t.Id).Distinct().Count());
        Assert.All(CleanupCatalog.All.Where(t => t.Category is CleanupCategory.BrowserCache or CleanupCategory.ShaderCache), t => Assert.True(t.OptIn));
        Assert.All(CleanupCatalog.All.Where(t => t.Category == CleanupCategory.ShaderCache), t => Assert.NotNull(t.WarningKey));
    }

    [Fact]
    public void Catalog_NeverTargetsBrowserPrivateData()
    {
        string[] forbidden = ["Cookies", "History", "Login Data", "Web Data", "Bookmarks", "places.sqlite", "logins.json"];
        foreach (var target in CleanupCatalog.All.Where(t => t.Category == CleanupCategory.BrowserCache))
        {
            foreach (var root in target.RootsProvider())
            {
                Assert.DoesNotContain(forbidden, f => Path.GetFileName(root).Equals(f, StringComparison.OrdinalIgnoreCase));
            }
        }
    }
}

using PerfPilot.Core.Processes;

namespace PerfPilot.Core.Tests;

public class ProcessClassifierTests
{
    private static readonly HashSet<string> UserGames = new(StringComparer.OrdinalIgnoreCase) { "mygame.exe" };
    private readonly ProcessClassifier _classifier = new(() => UserGames, @"C:\Windows");

    private static ProcessFacts Facts(string name, string? path, SignatureStatus sig = SignatureStatus.Valid, string? signer = null,
        string? publisher = null, int session = 1, string[]? services = null) => new()
    {
        Pid = 1234,
        Name = name,
        Path = path,
        Signature = sig,
        Signer = signer,
        Publisher = publisher,
        SessionId = session,
        HostedServices = services ?? [],
    };

    [Fact]
    public void WindowsCore_InSystemFolder_SignedByMicrosoft_IsProtected()
    {
        var a = _classifier.Assess(Facts("svchost", @"C:\Windows\System32\svchost.exe", signer: "Microsoft Windows | Microsoft Corporation", session: 0));
        Assert.Equal(ProcessCategory.SystemEssential, a.Category);
        Assert.True(a.IsProtected);
        Assert.False(a.CanTerminate);
    }

    [Fact]
    public void WindowsCoreName_OutsideSystemFolder_IsSuspicious_NotTrusted()
    {
        // Un nom de processus système ne suffit jamais : emplacement anormal = suspect.
        var a = _classifier.Assess(Facts("svchost", @"C:\Users\bob\AppData\Roaming\svchost.exe", SignatureStatus.Unsigned));
        Assert.Equal(ProcessCategory.Unknown, a.Category);
        Assert.True(a.IsSuspicious);
        Assert.False(a.CanTerminate);
    }

    [Fact]
    public void WindowsCoreName_InSystemFolder_NotSignedByMicrosoft_IsSuspicious()
    {
        var a = _classifier.Assess(Facts("lsass", @"C:\Windows\System32\lsass.exe", SignatureStatus.Valid, signer: "Evil Corp"));
        Assert.True(a.IsSuspicious);
    }

    [Fact]
    public void NvidiaDriverComponent_IsProtectedHardware()
    {
        var a = _classifier.Assess(Facts("NVDisplay.Container", @"C:\Program Files\NVIDIA Corporation\Display.NvContainer\NVDisplay.Container.exe", signer: "NVIDIA Corporation"));
        Assert.Equal(ProcessCategory.DriversHardware, a.Category);
        Assert.True(a.IsProtected);
    }

    [Fact]
    public void DriverStorePath_IsProtectedHardware()
    {
        var a = _classifier.Assess(Facts("RtkAudUService64", @"C:\Windows\System32\DriverStore\FileRepository\realtek.inf_amd64\RtkAudUService64.exe", signer: "Realtek Semiconductor Corp."));
        Assert.True(a.IsProtected);
    }

    [Fact]
    public void AntiCheat_WithExpectedPublisher_IsProtectedGaming()
    {
        var a = _classifier.Assess(Facts("vgc", @"C:\Program Files\Riot Vanguard\vgc.exe", signer: "Riot Games, Inc.", session: 0));
        Assert.Equal(ProcessCategory.Gaming, a.Category);
        Assert.True(a.IsProtected);
    }

    [Fact]
    public void AntiCheatName_WithWrongPublisher_IsSuspicious()
    {
        var a = _classifier.Assess(Facts("vgc", @"C:\Temp\vgc.exe", SignatureStatus.Unsigned));
        Assert.True(a.IsSuspicious);
        Assert.False(a.CanTerminate);
    }

    [Fact]
    public void GameLauncher_IsProtected()
    {
        var a = _classifier.Assess(Facts("steam", @"C:\Program Files (x86)\Steam\steam.exe", signer: "Valve Corp."));
        Assert.Equal(ProcessCategory.Gaming, a.Category);
        Assert.True(a.IsProtected);
    }

    [Fact]
    public void LauncherName_SignedBySomeoneElse_IsNotTreatedAsLauncher()
    {
        var a = _classifier.Assess(Facts("steam", @"C:\Users\bob\Downloads\steam.exe", SignatureStatus.Unsigned));
        Assert.NotEqual(ProcessCategory.Gaming, a.Category);
    }

    [Fact]
    public void GameInSteamLibrary_IsProtectedGame()
    {
        var a = _classifier.Assess(Facts("cs2", @"D:\SteamLibrary\steamapps\common\Counter-Strike Global Offensive\game\bin\win64\cs2.exe", signer: "Valve Corp."));
        Assert.Equal(ProcessCategory.Gaming, a.Category);
        Assert.True(a.IsProtected);
    }

    [Fact]
    public void GameFromUserProfile_IsDetected()
    {
        Assert.True(_classifier.IsGame(Facts("mygame", @"E:\Games\MyGame\mygame.exe", SignatureStatus.Unsigned)));
    }

    [Fact]
    public void CrashHandlerInGameFolder_IsNotAGame()
    {
        Assert.False(_classifier.IsGame(Facts("UnityCrashHandler64", @"D:\SteamLibrary\steamapps\common\X\UnityCrashHandler64.exe")));
    }

    [Fact]
    public void ProcessHostingServices_IsProtected()
    {
        var a = _classifier.Assess(Facts("someservice", @"C:\Program Files\Vendor\svc.exe", signer: "Vendor Inc.", session: 0, services: ["VendorSvc"]));
        Assert.True(a.IsProtected);
        Assert.Equal("proc.reason.hostsServices", a.ReasonKey);
    }

    [Fact]
    public void ThirdPartyAntivirus_IsProtected()
    {
        var a = _classifier.Assess(Facts("AvastUI", @"C:\Program Files\Avast Software\Avast\AvastUI.exe", signer: "AVAST Software s.r.o."));
        Assert.Equal(ProcessCategory.SystemEssential, a.Category);
        Assert.True(a.IsProtected);
    }

    [Fact]
    public void KnownOptional_RequiresVerifiedSigner()
    {
        var signed = _classifier.Assess(Facts("AdobeARM", @"C:\Program Files (x86)\Common Files\Adobe\ARM\1.0\AdobeARM.exe", signer: "Adobe Inc."));
        Assert.Equal(ProcessCategory.Optional, signed.Category);
        Assert.True(signed.CanTerminate);

        // Même nom, éditeur déclaré mais sans signature valide : pas considéré comme l'utilitaire connu.
        var fake = _classifier.Assess(Facts("AdobeARM", @"C:\Users\bob\AppData\Local\Temp\AdobeARM.exe", SignatureStatus.Unsigned, publisher: "Adobe Inc."));
        Assert.Equal(ProcessCategory.Unknown, fake.Category);
    }

    [Fact]
    public void PeripheralSoftware_CanBeClosed()
    {
        var a = _classifier.Assess(Facts("lghub", @"C:\Program Files\LGHUB\lghub.exe", signer: "Logitech Inc"));
        Assert.Equal(ProcessCategory.DriversHardware, a.Category);
        Assert.True(a.CanTerminate);
    }

    [Fact]
    public void SignedUserApp_IsBackground_AndTerminable()
    {
        var a = _classifier.Assess(Facts("Discord", @"C:\Users\bob\AppData\Local\Discord\app-1.0\Discord.exe", signer: "Discord Inc."));
        Assert.Equal(ProcessCategory.Background, a.Category);
        Assert.True(a.CanTerminate);
    }

    [Fact]
    public void UnsignedApp_IsUnknown()
    {
        var a = _classifier.Assess(Facts("tool", @"C:\Tools\tool.exe", SignatureStatus.Unsigned));
        Assert.Equal(ProcessCategory.Unknown, a.Category);
        Assert.Equal("proc.reason.unsigned", a.ReasonKey);
    }

    [Fact]
    public void InvalidSignature_IsFlaggedSuspicious()
    {
        var a = _classifier.Assess(Facts("tool", @"C:\Tools\tool.exe", SignatureStatus.Invalid));
        Assert.True(a.IsSuspicious);
    }

    [Fact]
    public void InaccessibleProcess_IsAlwaysProtected()
    {
        var a = _classifier.Assess(Facts("mystery", null, SignatureStatus.Unknown, session: 1));
        Assert.True(a.IsProtected);
        Assert.False(a.CanTerminate);
    }

    [Fact]
    public void KernelPseudoProcesses_AreProtected()
    {
        Assert.True(_classifier.Assess(Facts("System", null, SignatureStatus.Unknown, session: 0) with { Pid = 4 }).IsProtected);
        Assert.True(_classifier.Assess(Facts("Memory Compression", null, SignatureStatus.Unknown, session: 0)).IsProtected);
    }

    [Fact]
    public void CurrentProcess_IsProtected()
    {
        var a = _classifier.Assess(Facts("PerfPilot", @"C:\Apps\PerfPilot.exe") with { IsCurrentProcess = true });
        Assert.True(a.IsProtected);
    }

    [Fact]
    public void ParentOfProtectedProcess_IsProtected()
    {
        var a = _classifier.Assess(Facts("someLauncher", @"C:\Apps\launcher.exe", signer: "Some Co") with { IsParentOfProtected = true });
        Assert.True(a.IsProtected);
    }

    [Fact]
    public void ServiceSessionProcess_IsNotTerminable()
    {
        var a = _classifier.Assess(Facts("vendorsvc", @"C:\Program Files\Vendor\vendorsvc.exe", signer: "Vendor", session: 0));
        Assert.False(a.CanTerminate);
    }

    [Theory]
    [InlineData(0, 0, 0, 0, PerformanceImpact.None)]
    [InlineData(1, 0, 0, 0, PerformanceImpact.Low)]
    [InlineData(10, 0, 0, 0, PerformanceImpact.Medium)]
    [InlineData(40, 0, 0, 0, PerformanceImpact.High)]
    [InlineData(0, 0, 50, 0, PerformanceImpact.High)]
    [InlineData(0, 3_000_000_000L, 0, 0, PerformanceImpact.High)]
    [InlineData(0, 0, 0, 30_000_000, PerformanceImpact.High)]
    public void EstimateImpact_UsesMeasuredValues(double cpu, long ram, double gpu, double disk, PerformanceImpact expected) =>
        Assert.Equal(expected, ProcessClassifier.EstimateImpact(cpu, ram, gpu, disk, 16L * 1024 * 1024 * 1024));
}

using Microsoft.Win32;
using PerfPilot.Core.Safety;

namespace PerfPilot.Core.Tests;

public class UndoServiceTests
{
    private sealed class FakeHandler : IUndoHandler
    {
        public List<Guid> Undone { get; } = [];

        public string Kind => "fake";

        public bool Undo(UndoRecord record)
        {
            Undone.Add(record.Id);
            return true;
        }
    }

    [Fact]
    public void Undo_CallsHandler_Once_AndPersists()
    {
        using var tmp = new TempFolder();
        var path = Path.Combine(tmp.Path, "undo.json");
        var service = new UndoService(path);
        var handler = new FakeHandler();
        service.Register(handler);

        var record = service.Add("fake", "test change", new() { ["k"] = "v" });
        Assert.True(service.Undo(record.Id));
        Assert.False(service.Undo(record.Id));
        Assert.Single(handler.Undone);

        var reloaded = new UndoService(path);
        var stored = Assert.Single(reloaded.Records);
        Assert.True(stored.Undone);
        Assert.Equal("v", stored.Data["k"]);
    }

    [Fact]
    public void Undo_UnknownKind_ReturnsFalse()
    {
        using var tmp = new TempFolder();
        var service = new UndoService(Path.Combine(tmp.Path, "undo.json"));
        var record = service.Add("nobody-handles-this", "x", []);
        Assert.False(service.Undo(record.Id));
    }
}

public class ActionHistoryTests
{
    [Fact]
    public void Add_And_Load_MostRecentFirst()
    {
        using var tmp = new TempFolder();
        var history = new ActionHistory(Path.Combine(tmp.Path, "history.jsonl"));
        history.Add("cleanup", "first", true);
        history.Add("startup", "second\nwith newline", false);

        var entries = history.Load();
        Assert.Equal(2, entries.Count);
        Assert.StartsWith("second", entries[0].Message);
        Assert.False(entries[0].Success);

        history.Clear();
        Assert.Empty(history.Load());
    }
}

public class RegistryBackupTests
{
    private const string TestKey = @"Software\PerfPilotTests";

    [Fact]
    public void CaptureAndRestore_RestoresPreviousValue()
    {
        var key = TestKey + "\\" + Guid.NewGuid().ToString("N");
        try
        {
            using (var k = Registry.CurrentUser.CreateSubKey(key))
            {
                k.SetValue("Setting", 1, RegistryValueKind.DWord);
            }

            var backup = RegistryBackup.Capture(RegistryHive.CurrentUser, key, "Setting");
            using (var k = Registry.CurrentUser.CreateSubKey(key))
            {
                k.SetValue("Setting", 0, RegistryValueKind.DWord);
            }

            Assert.True(RegistryBackup.Restore(backup));
            using var check = Registry.CurrentUser.OpenSubKey(key);
            Assert.Equal(1, check!.GetValue("Setting"));
        }
        finally
        {
            Registry.CurrentUser.DeleteSubKeyTree(TestKey, throwOnMissingSubKey: false);
        }
    }

    [Fact]
    public void Restore_DeletesValue_ThatDidNotExistBefore()
    {
        var key = TestKey + "\\" + Guid.NewGuid().ToString("N");
        try
        {
            var backup = RegistryBackup.Capture(RegistryHive.CurrentUser, key, "Bin");
            using (var k = Registry.CurrentUser.CreateSubKey(key))
            {
                k.SetValue("Bin", new byte[] { 3, 0, 0, 0 }, RegistryValueKind.Binary);
            }

            Assert.True(RegistryBackup.Restore(backup));
            using var check = Registry.CurrentUser.OpenSubKey(key);
            Assert.Null(check!.GetValue("Bin"));
        }
        finally
        {
            Registry.CurrentUser.DeleteSubKeyTree(TestKey, throwOnMissingSubKey: false);
        }
    }

    [Fact]
    public void BinaryValues_RoundTrip()
    {
        var key = TestKey + "\\" + Guid.NewGuid().ToString("N");
        try
        {
            byte[] original = [2, 0, 0, 0, 1, 2, 3, 4, 5, 6, 7, 8];
            using (var k = Registry.CurrentUser.CreateSubKey(key))
            {
                k.SetValue("Bin", original, RegistryValueKind.Binary);
            }

            var backup = RegistryBackup.Capture(RegistryHive.CurrentUser, key, "Bin");
            using (var k = Registry.CurrentUser.CreateSubKey(key))
            {
                k.SetValue("Bin", new byte[] { 3 }, RegistryValueKind.Binary);
            }

            RegistryBackup.Restore(backup);
            using var check = Registry.CurrentUser.OpenSubKey(key);
            Assert.Equal(original, (byte[])check!.GetValue("Bin")!);
        }
        finally
        {
            Registry.CurrentUser.DeleteSubKeyTree(TestKey, throwOnMissingSubKey: false);
        }
    }
}

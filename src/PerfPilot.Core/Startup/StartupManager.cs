using System.Diagnostics;
using System.Diagnostics.Eventing.Reader;
using System.Xml.Linq;
using Microsoft.Win32;
using PerfPilot.Core.Common;
using PerfPilot.Core.Safety;

namespace PerfPilot.Core.Startup;

/// <summary>
/// Liste et active/désactive les programmes lancés au démarrage, avec le même mécanisme
/// que le Gestionnaire des tâches (clés "StartupApproved") : rien n'est supprimé,
/// chaque modification est sauvegardée et annulable.
/// </summary>
public sealed class StartupManager
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string Run32Key = @"Software\WOW6432Node\Microsoft\Windows\CurrentVersion\Run";
    private const string ApprovedBase = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\";

    private readonly UndoService _undo;
    private readonly ActionHistory _history;

    public StartupManager(UndoService undo, ActionHistory history)
    {
        _undo = undo;
        _history = history;
    }

    public static ApprovedLocation GetApprovedLocation(StartupSource source) => source switch
    {
        StartupSource.RegistryCurrentUser => new(RegistryHive.CurrentUser, ApprovedBase + "Run"),
        StartupSource.RegistryLocalMachine => new(RegistryHive.LocalMachine, ApprovedBase + "Run"),
        StartupSource.RegistryLocalMachine32 => new(RegistryHive.LocalMachine, ApprovedBase + "Run32"),
        StartupSource.StartupFolderUser => new(RegistryHive.CurrentUser, ApprovedBase + "StartupFolder"),
        StartupSource.StartupFolderCommon => new(RegistryHive.LocalMachine, ApprovedBase + "StartupFolder"),
        _ => throw new ArgumentOutOfRangeException(nameof(source)),
    };

    public IReadOnlyList<StartupEntry> GetEntries()
    {
        var delays = ReadMeasuredDelays();
        var entries = new List<StartupEntry>();
        entries.AddRange(ReadRunKey(RegistryHive.CurrentUser, RunKey, StartupSource.RegistryCurrentUser));
        entries.AddRange(ReadRunKey(RegistryHive.LocalMachine, RunKey, StartupSource.RegistryLocalMachine));
        entries.AddRange(ReadRunKey(RegistryHive.LocalMachine, Run32Key, StartupSource.RegistryLocalMachine32));
        entries.AddRange(ReadFolder(Environment.GetFolderPath(Environment.SpecialFolder.Startup), StartupSource.StartupFolderUser));
        entries.AddRange(ReadFolder(Environment.GetFolderPath(Environment.SpecialFolder.CommonStartup), StartupSource.StartupFolderCommon));

        return entries
            .Select(e => e with
            {
                Publisher = GetPublisher(e.ExecutablePath),
                MeasuredDelay = e.ExecutablePath is not null && delays.TryGetValue(Path.GetFileName(e.ExecutablePath), out var d) ? d : null,
            })
            .OrderBy(e => e.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }

    /// <summary>Active ou désactive une entrée. Retourne false si les droits manquent.</summary>
    public bool SetEnabled(StartupEntry entry, bool enabled, string description)
    {
        if (entry.RequiresAdmin && !AdminHelper.IsElevated)
        {
            return false;
        }

        var location = GetApprovedLocation(entry.Source);
        try
        {
            var backup = RegistryBackup.Capture(location.Hive, location.KeyPath, entry.ApprovedValueName);
            using var baseKey = RegistryKey.OpenBaseKey(location.Hive, RegistryView.Registry64);
            using var key = baseKey.CreateSubKey(location.KeyPath, writable: true);
            key.SetValue(entry.ApprovedValueName, StartupCommandParser.BuildApprovedValue(enabled, DateTime.UtcNow), RegistryValueKind.Binary);

            var record = _undo.Add(RegistryBackup.KindName, description, backup);
            _history.Add("startup", description, true, record.Id);
            return true;
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException or IOException)
        {
            _history.Add("startup", description, false);
            return false;
        }
    }

    private static IEnumerable<StartupEntry> ReadRunKey(RegistryHive hive, string keyPath, StartupSource source)
    {
        var approved = ReadApprovedValues(source);
        using var baseKey = RegistryKey.OpenBaseKey(hive, RegistryView.Registry64);
        using var key = baseKey.OpenSubKey(keyPath, writable: false);
        if (key is null)
        {
            yield break;
        }

        foreach (var name in key.GetValueNames())
        {
            if (string.IsNullOrEmpty(name))
            {
                continue;
            }

            var command = key.GetValue(name)?.ToString() ?? string.Empty;
            yield return new StartupEntry
            {
                Name = name,
                Command = command,
                Source = source,
                Enabled = StartupCommandParser.IsEnabled(approved.GetValueOrDefault(name)),
                ExecutablePath = StartupCommandParser.ExtractExecutable(command),
                ApprovedValueName = name,
            };
        }
    }

    private static IEnumerable<StartupEntry> ReadFolder(string folder, StartupSource source)
    {
        if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder))
        {
            yield break;
        }

        var approved = ReadApprovedValues(source);
        foreach (var file in Directory.EnumerateFiles(folder))
        {
            var fileName = Path.GetFileName(file);
            if (fileName.Equals("desktop.ini", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var target = file.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase) ? ResolveShortcut(file) : file;
            yield return new StartupEntry
            {
                Name = Path.GetFileNameWithoutExtension(file),
                Command = target ?? file,
                Source = source,
                Enabled = StartupCommandParser.IsEnabled(approved.GetValueOrDefault(fileName)),
                ExecutablePath = target ?? file,
                ApprovedValueName = fileName,
            };
        }
    }

    private static Dictionary<string, byte[]> ReadApprovedValues(StartupSource source)
    {
        var result = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
        var location = GetApprovedLocation(source);
        try
        {
            using var baseKey = RegistryKey.OpenBaseKey(location.Hive, RegistryView.Registry64);
            using var key = baseKey.OpenSubKey(location.KeyPath, writable: false);
            if (key is null)
            {
                return result;
            }

            foreach (var name in key.GetValueNames())
            {
                if (key.GetValue(name) is byte[] bytes)
                {
                    result[name] = bytes;
                }
            }
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException)
        {
        }

        return result;
    }

    private static string? ResolveShortcut(string lnkPath)
    {
        try
        {
            var shellType = Type.GetTypeFromProgID("WScript.Shell");
            if (shellType is null)
            {
                return null;
            }

            dynamic shell = Activator.CreateInstance(shellType)!;
            try
            {
                dynamic shortcut = shell.CreateShortcut(lnkPath);
                string target = shortcut.TargetPath;
                return string.IsNullOrWhiteSpace(target) ? null : target;
            }
            finally
            {
                System.Runtime.InteropServices.Marshal.FinalReleaseComObject(shell);
            }
        }
        catch (Exception ex) when (ex is System.Runtime.InteropServices.COMException or Microsoft.CSharp.RuntimeBinder.RuntimeBinderException or InvalidCastException)
        {
            return null;
        }
    }

    private static string? GetPublisher(string? path)
    {
        if (path is null || !File.Exists(path))
        {
            return null;
        }

        try
        {
            var company = FileVersionInfo.GetVersionInfo(path).CompanyName;
            return string.IsNullOrWhiteSpace(company) ? null : company.Trim();
        }
        catch (FileNotFoundException)
        {
            return null;
        }
    }

    /// <summary>
    /// Lit les retards mesurés par Windows lui-même (événement 101 du journal
    /// Microsoft-Windows-Diagnostics-Performance/Operational). Nécessite souvent les droits
    /// administrateur ; sans eux, l'impact est indiqué comme "non mesuré".
    /// </summary>
    private static Dictionary<string, TimeSpan> ReadMeasuredDelays()
    {
        var result = new Dictionary<string, TimeSpan>(StringComparer.OrdinalIgnoreCase);
        try
        {
            var query = new EventLogQuery("Microsoft-Windows-Diagnostics-Performance/Operational", PathType.LogName, "*[System[(EventID=101)]]")
            {
                ReverseDirection = true,
            };
            using var reader = new EventLogReader(query);
            int read = 0;
            for (var record = reader.ReadEvent(); record is not null && read < 200; record = reader.ReadEvent(), read++)
            {
                using (record)
                {
                    var xml = XDocument.Parse(record.ToXml());
                    XNamespace ns = "http://schemas.microsoft.com/win/2004/08/events/event";
                    var data = xml.Descendants(ns + "Data").ToDictionary(d => (string?)d.Attribute("Name") ?? string.Empty, d => d.Value);
                    if (data.TryGetValue("Name", out var name) && data.TryGetValue("DegradationTime", out var degradation)
                        && long.TryParse(degradation, out var ms) && !result.ContainsKey(name))
                    {
                        result[name] = TimeSpan.FromMilliseconds(ms);
                    }
                }
            }
        }
        catch (Exception ex) when (ex is EventLogException or UnauthorizedAccessException or System.Xml.XmlException)
        {
        }

        return result;
    }
}

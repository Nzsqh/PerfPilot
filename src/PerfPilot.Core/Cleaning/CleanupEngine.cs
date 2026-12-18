using System.Diagnostics;
using PerfPilot.Core.Common;

namespace PerfPilot.Core.Cleaning;

/// <summary>
/// Analyse et supprime les fichiers des cibles de nettoyage.
/// Règles de sécurité :
/// - un fichier n'est supprimé que s'il est à l'intérieur de sa racine (PathGuard) ;
/// - les liens symboliques et jonctions ne sont jamais suivis ;
/// - un fichier verrouillé (en cours d'utilisation) est simplement ignoré ;
/// - les fichiers trop récents sont conservés (âge minimal par cible).
/// </summary>
public sealed class CleanupEngine
{
    private readonly Func<DateTime> _utcNow;
    private readonly Func<bool> _isElevated;
    private readonly Func<string, bool> _isProcessRunning;
    private readonly RecycleBinService _recycleBin;

    public CleanupEngine()
        : this(() => DateTime.UtcNow, () => AdminHelper.IsElevated, IsRunning, new RecycleBinService())
    {
    }

    internal CleanupEngine(Func<DateTime> utcNow, Func<bool> isElevated, Func<string, bool> isProcessRunning, RecycleBinService recycleBin)
    {
        _utcNow = utcNow;
        _isElevated = isElevated;
        _isProcessRunning = isProcessRunning;
        _recycleBin = recycleBin;
    }

    public CleanupScanResult Scan(CleanupTarget target, CancellationToken cancellationToken = default)
    {
        if (target.Category == CleanupCategory.RecycleBin)
        {
            var (size, count) = _recycleBin.Query();
            return new CleanupScanResult
            {
                Target = target,
                Status = count > 0 ? ScanStatus.Ok : ScanStatus.NothingFound,
                TotalBytes = size,
                Files = count > 0 ? [new CleanupFile("$Recycle.Bin", size, string.Empty)] : [],
            };
        }

        if (target.RequiresAdmin && !_isElevated())
        {
            return new CleanupScanResult { Target = target, Status = ScanStatus.NeedsAdmin };
        }

        var blocking = target.BlockingProcesses.FirstOrDefault(_isProcessRunning);
        if (blocking is not null)
        {
            return new CleanupScanResult { Target = target, Status = ScanStatus.BlockedByRunningProcess, BlockingProcess = blocking };
        }

        var files = new List<CleanupFile>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var now = _utcNow();

        foreach (var root in SafeRoots(target))
        {
            var options = new EnumerationOptions
            {
                RecurseSubdirectories = target.Recursive,
                IgnoreInaccessible = true,
                AttributesToSkip = FileAttributes.ReparsePoint | FileAttributes.System,
                ReturnSpecialDirectories = false,
            };

            foreach (var pattern in target.Patterns)
            {
                IEnumerable<FileInfo> enumerable;
                try
                {
                    enumerable = new DirectoryInfo(root).EnumerateFiles(pattern, options);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    continue;
                }

                foreach (var file in enumerable)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    try
                    {
                        var lastTouch = file.LastWriteTimeUtc > file.CreationTimeUtc ? file.LastWriteTimeUtc : file.CreationTimeUtc;
                        if (now - lastTouch < target.MinAge)
                        {
                            continue;
                        }

                        if (!PathGuard.IsInside(root, file.FullName) || !seen.Add(file.FullName))
                        {
                            continue;
                        }

                        files.Add(new CleanupFile(file.FullName, file.Length, root));
                    }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                    {
                        // Fichier disparu ou inaccessible pendant l'analyse : ignoré.
                    }
                }
            }
        }

        return new CleanupScanResult
        {
            Target = target,
            Status = files.Count > 0 ? ScanStatus.Ok : ScanStatus.NothingFound,
            Files = files,
            TotalBytes = files.Sum(f => f.Size),
        };
    }

    public CleanupRunResult Clean(CleanupScanResult scan, CancellationToken cancellationToken = default)
    {
        var result = new CleanupRunResult { Target = scan.Target };
        if (scan.Status != ScanStatus.Ok)
        {
            return result;
        }

        if (scan.Target.Category == CleanupCategory.RecycleBin)
        {
            var (before, _) = _recycleBin.Query();
            if (_recycleBin.Empty())
            {
                var (after, _) = _recycleBin.Query();
                result.FreedBytes = Math.Max(0, before - after);
                result.DeletedFiles = 1;
            }

            return result;
        }

        // Les processus bloquants ont pu être lancés entre l'analyse et le nettoyage.
        if (scan.Target.BlockingProcesses.Any(_isProcessRunning))
        {
            result.SkippedFiles = scan.FileCount;
            return result;
        }

        foreach (var file in scan.Files)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!PathGuard.IsInside(file.Root, file.Path) || PathGuard.HasReparsePointBetween(file.Root, file.Path))
            {
                result.SkippedFiles++;
                continue;
            }

            try
            {
                var info = new FileInfo(file.Path);
                if (!info.Exists)
                {
                    continue;
                }

                var size = info.Length;
                if (info.IsReadOnly)
                {
                    info.IsReadOnly = false;
                }

                info.Delete();
                result.DeletedFiles++;
                result.FreedBytes += size;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Fichier en cours d'utilisation ou protégé : on n'insiste pas.
                result.SkippedFiles++;
            }
        }

        if (scan.Target.DeleteEmptyDirectories)
        {
            foreach (var root in scan.Files.Select(f => f.Root).Distinct(StringComparer.OrdinalIgnoreCase))
            {
                result.DeletedDirectories += DeleteEmptyDirectories(root);
            }
        }

        return result;
    }

    /// <summary>Supprime les sous-dossiers vides (du plus profond au moins profond), jamais la racine.</summary>
    internal static int DeleteEmptyDirectories(string root)
    {
        int count = 0;
        List<string> directories;
        try
        {
            directories = Directory.EnumerateDirectories(root, "*", new EnumerationOptions
            {
                RecurseSubdirectories = true,
                IgnoreInaccessible = true,
                AttributesToSkip = FileAttributes.ReparsePoint,
            }).OrderByDescending(d => d.Length).ToList();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return 0;
        }

        foreach (var dir in directories)
        {
            if (!PathGuard.IsInside(root, dir))
            {
                continue;
            }

            try
            {
                if (!Directory.EnumerateFileSystemEntries(dir).Any())
                {
                    Directory.Delete(dir, recursive: false);
                    count++;
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
            }
        }

        return count;
    }

    private static List<string> SafeRoots(CleanupTarget target)
    {
        var result = new List<string>();
        try
        {
            foreach (var root in target.RootsProvider().Distinct(StringComparer.OrdinalIgnoreCase))
            {
                if (!PathGuard.IsAcceptableRoot(root) || !Directory.Exists(root))
                {
                    continue;
                }

                if (File.GetAttributes(root).HasFlag(FileAttributes.ReparsePoint))
                {
                    continue;
                }

                result.Add(root);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }

        return result;
    }

    private static bool IsRunning(string processName)
    {
        var processes = Process.GetProcessesByName(processName);
        var running = processes.Length > 0;
        foreach (var p in processes)
        {
            p.Dispose();
        }

        return running;
    }
}

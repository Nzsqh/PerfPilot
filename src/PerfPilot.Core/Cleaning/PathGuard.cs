namespace PerfPilot.Core.Cleaning;

/// <summary>
/// Garde-fou : un fichier n'est supprimé que s'il se trouve réellement à l'intérieur
/// du dossier racine prévu, sans passer par un lien symbolique ou une jonction.
/// </summary>
public static class PathGuard
{
    private static readonly string[] ForbiddenRoots = BuildForbiddenRoots();

    public static bool IsInside(string root, string candidate)
    {
        if (string.IsNullOrWhiteSpace(root) || string.IsNullOrWhiteSpace(candidate))
        {
            return false;
        }

        string fullRoot;
        string fullCandidate;
        try
        {
            fullRoot = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));
            fullCandidate = Path.GetFullPath(candidate);
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return false;
        }

        var prefix = fullRoot + Path.DirectorySeparatorChar;
        return fullCandidate.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)
               && fullCandidate.Length > prefix.Length;
    }

    /// <summary>
    /// Refuse comme racine de nettoyage un lecteur entier ou un dossier système majeur
    /// (protection contre une erreur de configuration).
    /// </summary>
    public static bool IsAcceptableRoot(string root)
    {
        if (string.IsNullOrWhiteSpace(root))
        {
            return false;
        }

        string full;
        try
        {
            full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return false;
        }

        var driveRoot = Path.GetPathRoot(full);
        if (driveRoot is null || string.Equals(driveRoot.TrimEnd('\\', '/'), full.TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        return !ForbiddenRoots.Any(f => f.Equals(full, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Vrai si le chemin ou l'un de ses parents (jusqu'à la racine) est un point d'analyse (lien/jonction).</summary>
    public static bool HasReparsePointBetween(string root, string path)
    {
        try
        {
            var rootFull = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));
            var current = new FileInfo(path).FullName;
            while (current.Length > rootFull.Length)
            {
                var attributes = File.GetAttributes(current);
                if (attributes.HasFlag(FileAttributes.ReparsePoint))
                {
                    return true;
                }

                current = Path.GetDirectoryName(current) ?? rootFull;
            }

            return false;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return true;
        }
    }

    private static string[] BuildForbiddenRoots()
    {
        var list = new List<string>();
        foreach (var folder in new[]
                 {
                     Environment.SpecialFolder.Windows,
                     Environment.SpecialFolder.System,
                     Environment.SpecialFolder.SystemX86,
                     Environment.SpecialFolder.ProgramFiles,
                     Environment.SpecialFolder.ProgramFilesX86,
                     Environment.SpecialFolder.UserProfile,
                     Environment.SpecialFolder.LocalApplicationData,
                     Environment.SpecialFolder.ApplicationData,
                     Environment.SpecialFolder.CommonApplicationData,
                     Environment.SpecialFolder.MyDocuments,
                     Environment.SpecialFolder.Desktop,
                 })
        {
            var path = Environment.GetFolderPath(folder);
            if (!string.IsNullOrEmpty(path))
            {
                list.Add(Path.TrimEndingDirectorySeparator(path));
            }
        }

        return [.. list];
    }
}

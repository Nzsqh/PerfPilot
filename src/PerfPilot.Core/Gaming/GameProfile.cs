using PerfPilot.Core.Common;

namespace PerfPilot.Core.Gaming;

public enum PowerPlanChoice
{
    Keep,
    BestPerformance,
}

/// <summary>Profil de Mode Gaming. Le profil "par défaut" s'applique aux jeux sans profil dédié.</summary>
public sealed class GameProfile
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = "Profil";

    /// <summary>Nom de l'exécutable du jeu (ex. "cs2.exe"). Vide pour le profil par défaut.</summary>
    public string Executable { get; set; } = string.Empty;

    public PowerPlanChoice PowerPlan { get; set; } = PowerPlanChoice.BestPerformance;
    public bool DisableNotifications { get; set; } = true;

    /// <summary>Applications à mettre en pause pendant la partie (noms d'exécutables choisis par l'utilisateur).</summary>
    public List<string> SuspendProcesses { get; set; } = [];

    /// <summary>Applications à fermer proprement au lancement du mode (noms choisis par l'utilisateur).</summary>
    public List<string> CloseProcesses { get; set; } = [];

    public bool IsDefault => string.IsNullOrWhiteSpace(Executable);
}

public sealed class GameProfileStore
{
    private readonly string _path;

    public GameProfileStore(string? path = null) => _path = path ?? AppPaths.GameProfilesFile;

    public List<GameProfile> Load()
    {
        var profiles = JsonFile.Read<List<GameProfile>>(_path) ?? [];
        if (!profiles.Any(p => p.IsDefault))
        {
            profiles.Insert(0, new GameProfile { Name = "Default" });
        }

        return profiles;
    }

    public void Save(IEnumerable<GameProfile> profiles) => JsonFile.Write(_path, profiles.ToList());

    public static string NormalizeExecutable(string executable)
    {
        var name = Path.GetFileName(executable.Trim());
        return name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? name : name + ".exe";
    }

    public static GameProfile Resolve(IEnumerable<GameProfile> profiles, string? gameExecutable)
    {
        var list = profiles.ToList();
        if (!string.IsNullOrWhiteSpace(gameExecutable))
        {
            var normalized = NormalizeExecutable(gameExecutable);
            var match = list.FirstOrDefault(p => !p.IsDefault && p.Executable.Equals(normalized, StringComparison.OrdinalIgnoreCase));
            if (match is not null)
            {
                return match;
            }
        }

        return list.FirstOrDefault(p => p.IsDefault) ?? new GameProfile { Name = "Default" };
    }
}

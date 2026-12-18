using System.Text.Json;
using System.Text.Json.Serialization;

namespace PerfPilot.Core.Common;

/// <summary>Lecture/écriture atomique de fichiers JSON.</summary>
public static class JsonFile
{
    public static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter() },
    };

    public static T? Read<T>(string path)
    {
        try
        {
            if (!File.Exists(path))
            {
                return default;
            }

            var json = File.ReadAllText(path);
            return JsonSerializer.Deserialize<T>(json, Options);
        }
        catch (JsonException)
        {
            // Fichier corrompu : on le met de côté au lieu de planter.
            TryBackupCorrupted(path);
            return default;
        }
        catch (IOException)
        {
            return default;
        }
    }

    public static void Write<T>(string path, T value)
    {
        var dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir))
        {
            Directory.CreateDirectory(dir);
        }

        var tmp = path + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(value, Options));
        File.Move(tmp, path, overwrite: true);
    }

    private static void TryBackupCorrupted(string path)
    {
        try
        {
            File.Move(path, path + ".corrupted-" + DateTime.Now.ToString("yyyyMMddHHmmss"), overwrite: true);
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }
}

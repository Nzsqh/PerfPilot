using Microsoft.Win32;

namespace PerfPilot.Core.Safety;

/// <summary>
/// Sauvegarde et restauration exacte d'une valeur de registre (existence, type et contenu).
/// Utilisé pour toutes les modifications de registre afin qu'elles soient réversibles.
/// </summary>
public sealed class RegistryBackup : IUndoHandler
{
    public const string KindName = "registry-value";

    public string Kind => KindName;

    public static Dictionary<string, string?> Capture(RegistryHive hive, string keyPath, string valueName)
    {
        var data = new Dictionary<string, string?>
        {
            ["hive"] = hive.ToString(),
            ["key"] = keyPath,
            ["name"] = valueName,
            ["existed"] = "false",
        };

        using var baseKey = RegistryKey.OpenBaseKey(hive, RegistryView.Registry64);
        using var key = baseKey.OpenSubKey(keyPath, writable: false);
        if (key is null)
        {
            return data;
        }

        var value = key.GetValue(valueName, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
        if (value is null)
        {
            return data;
        }

        var kind = key.GetValueKind(valueName);
        data["existed"] = "true";
        data["kind"] = kind.ToString();
        data["value"] = Serialize(value, kind);
        return data;
    }

    public bool Undo(UndoRecord record) => Restore(record.Data);

    public static bool Restore(IReadOnlyDictionary<string, string?> data)
    {
        try
        {
            var hive = Enum.Parse<RegistryHive>(data["hive"]!);
            var keyPath = data["key"]!;
            var name = data["name"]!;
            using var baseKey = RegistryKey.OpenBaseKey(hive, RegistryView.Registry64);

            if (data["existed"] != "true")
            {
                using var existing = baseKey.OpenSubKey(keyPath, writable: true);
                existing?.DeleteValue(name, throwOnMissingValue: false);
                return true;
            }

            using var key = baseKey.CreateSubKey(keyPath, writable: true);
            var kind = Enum.Parse<RegistryValueKind>(data["kind"]!);
            key.SetValue(name, Deserialize(data["value"], kind), kind);
            return true;
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException or IOException or KeyNotFoundException or ArgumentException)
        {
            return false;
        }
    }

    private static string Serialize(object value, RegistryValueKind kind) => kind switch
    {
        RegistryValueKind.Binary => Convert.ToBase64String((byte[])value),
        RegistryValueKind.MultiString => string.Join('\0', (string[])value),
        RegistryValueKind.DWord => Convert.ToInt32(value, System.Globalization.CultureInfo.InvariantCulture).ToString(System.Globalization.CultureInfo.InvariantCulture),
        RegistryValueKind.QWord => Convert.ToInt64(value, System.Globalization.CultureInfo.InvariantCulture).ToString(System.Globalization.CultureInfo.InvariantCulture),
        _ => value.ToString() ?? string.Empty,
    };

    private static object Deserialize(string? value, RegistryValueKind kind) => kind switch
    {
        RegistryValueKind.Binary => Convert.FromBase64String(value ?? string.Empty),
        RegistryValueKind.MultiString => (value ?? string.Empty).Split('\0'),
        RegistryValueKind.DWord => int.Parse(value ?? "0", System.Globalization.CultureInfo.InvariantCulture),
        RegistryValueKind.QWord => long.Parse(value ?? "0", System.Globalization.CultureInfo.InvariantCulture),
        _ => value ?? string.Empty,
    };
}

namespace PerfPilot.Core.Startup;

/// <summary>Extraction du chemin d'exécutable d'une ligne de commande de démarrage.</summary>
public static class StartupCommandParser
{
    private static readonly string[] Extensions = [".exe", ".bat", ".cmd", ".com", ".lnk", ".vbs", ".ps1"];

    public static string? ExtractExecutable(string? command)
    {
        if (string.IsNullOrWhiteSpace(command))
        {
            return null;
        }

        var text = Environment.ExpandEnvironmentVariables(command.Trim());
        if (text.StartsWith('"'))
        {
            var end = text.IndexOf('"', 1);
            return end > 1 ? text[1..end] : text.Trim('"');
        }

        foreach (var ext in Extensions)
        {
            var index = text.IndexOf(ext, StringComparison.OrdinalIgnoreCase);
            if (index > 0)
            {
                var candidateEnd = index + ext.Length;
                if (candidateEnd == text.Length || text[candidateEnd] == ' ')
                {
                    return text[..candidateEnd];
                }
            }
        }

        var space = text.IndexOf(' ');
        return space > 0 ? text[..space] : text;
    }

    /// <summary>
    /// Interprète une valeur binaire StartupApproved : le bit de poids faible du premier octet
    /// indique "désactivé" (02/06 = activé, 03/07 = désactivé). Valeur absente = activé.
    /// </summary>
    public static bool IsEnabled(byte[]? approvedValue) =>
        approvedValue is null || approvedValue.Length == 0 || (approvedValue[0] & 0x1) == 0;

    public static byte[] BuildApprovedValue(bool enabled, DateTime nowUtc)
    {
        var bytes = new byte[12];
        bytes[0] = enabled ? (byte)0x02 : (byte)0x03;
        if (!enabled)
        {
            BitConverter.GetBytes(nowUtc.ToFileTimeUtc()).CopyTo(bytes, 4);
        }

        return bytes;
    }
}

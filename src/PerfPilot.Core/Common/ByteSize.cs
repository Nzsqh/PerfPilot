using System.Globalization;

namespace PerfPilot.Core.Common;

/// <summary>Formatage lisible des tailles en octets (Ko, Mo, Go...).</summary>
public static class ByteSize
{
    private static readonly string[] UnitsFr = ["o", "Ko", "Mo", "Go", "To"];
    private static readonly string[] UnitsEn = ["B", "KB", "MB", "GB", "TB"];

    public static string Format(long bytes, string language = "fr")
    {
        var units = language == "en" ? UnitsEn : UnitsFr;
        var culture = language == "en" ? CultureInfo.GetCultureInfo("en-US") : CultureInfo.GetCultureInfo("fr-FR");
        double value = Math.Abs((double)bytes);
        int unit = 0;
        while (value >= 1024 && unit < units.Length - 1)
        {
            value /= 1024;
            unit++;
        }

        var sign = bytes < 0 ? "-" : string.Empty;
        var format = unit == 0 ? "0" : value >= 100 ? "0" : value >= 10 ? "0.#" : "0.##";
        return sign + value.ToString(format, culture) + " " + units[unit];
    }
}

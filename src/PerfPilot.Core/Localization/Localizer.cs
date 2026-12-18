using System.Globalization;
using System.Text.Json;

namespace PerfPilot.Core.Localization;

/// <summary>
/// Traductions chargées depuis des fichiers JSON intégrés (fr.json, en.json).
/// Pour ajouter une langue : créer "xx.json" avec les mêmes clés et l'ajouter au .csproj.
/// </summary>
public sealed class Localizer
{
    public static readonly IReadOnlyList<string> SupportedLanguages = ["fr", "en"];

    private static readonly Lazy<Localizer> LazyInstance = new(() => new Localizer());
    private readonly Dictionary<string, Dictionary<string, string>> _languages = new(StringComparer.OrdinalIgnoreCase);
    private Dictionary<string, string> _current;
    private Dictionary<string, string> _fallback;

    public Localizer()
    {
        foreach (var lang in SupportedLanguages)
        {
            _languages[lang] = LoadEmbedded(lang);
        }

        _fallback = _languages["fr"];
        _current = _fallback;
        Language = "fr";
    }

    public static Localizer Instance => LazyInstance.Value;

    public string Language { get; private set; }

    public CultureInfo Culture => CultureInfo.GetCultureInfo(Language == "en" ? "en-US" : "fr-FR");

    public event EventHandler? LanguageChanged;

    public string this[string key] => _current.TryGetValue(key, out var value)
        ? value
        : _fallback.TryGetValue(key, out var fallback) ? fallback : $"[{key}]";

    public string Format(string key, params object[] args) => string.Format(Culture, this[key], args);

    public IReadOnlyCollection<string> Keys(string language) => _languages[language].Keys;

    public void SetLanguage(string language)
    {
        if (!_languages.TryGetValue(language, out var dict))
        {
            language = "fr";
            dict = _languages["fr"];
        }

        Language = language;
        _current = dict;
        CultureInfo.CurrentUICulture = Culture;
        LanguageChanged?.Invoke(this, EventArgs.Empty);
    }

    private static Dictionary<string, string> LoadEmbedded(string language)
    {
        var assembly = typeof(Localizer).Assembly;
        using var stream = assembly.GetManifestResourceStream($"PerfPilot.Core.Localization.{language}.json");
        if (stream is null)
        {
            return [];
        }

        return JsonSerializer.Deserialize<Dictionary<string, string>>(stream) ?? [];
    }
}

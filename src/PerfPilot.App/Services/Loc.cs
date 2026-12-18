using System.ComponentModel;
using System.Windows.Data;
using System.Windows.Markup;
using PerfPilot.Core.Localization;

namespace PerfPilot.App.Services;

/// <summary>Pont entre le Localizer et le XAML : les textes se mettent à jour à chaud lors d'un changement de langue.</summary>
public sealed class Loc : INotifyPropertyChanged
{
    private Loc() => Localizer.Instance.LanguageChanged += (_, _) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs("Item[]"));

    public static Loc Instance { get; } = new();

    public event PropertyChangedEventHandler? PropertyChanged;

    public string this[string key] => Localizer.Instance[key];
}

/// <summary>Extension de balisage : Text="{l:Tr nav.dashboard}".</summary>
[MarkupExtensionReturnType(typeof(object))]
public sealed class TrExtension : MarkupExtension
{
    public TrExtension()
    {
    }

    public TrExtension(string key) => Key = key;

    [ConstructorArgument("key")]
    public string Key { get; set; } = string.Empty;

    public override object ProvideValue(IServiceProvider serviceProvider)
    {
        var binding = new Binding($"[{Key}]") { Source = Loc.Instance, Mode = BindingMode.OneWay };
        return binding.ProvideValue(serviceProvider);
    }
}

/// <summary>
/// Traduit une clé fournie par liaison de données. La seconde liaison (vers Loc.Instance)
/// ne sert qu'à rafraîchir le texte lors d'un changement de langue.
/// </summary>
public sealed class TranslateConverter : IMultiValueConverter
{
    public static TranslateConverter Instance { get; } = new();

    public object Convert(object[] values, Type targetType, object parameter, System.Globalization.CultureInfo culture) =>
        values.Length > 0 && values[0] is string key ? Localizer.Instance[key] : string.Empty;

    public object[] ConvertBack(object value, Type[] targetTypes, object parameter, System.Globalization.CultureInfo culture) =>
        throw new NotSupportedException();
}

public sealed class InverseBoolConverter : IValueConverter
{
    public static InverseBoolConverter Instance { get; } = new();

    public object Convert(object value, Type targetType, object parameter, System.Globalization.CultureInfo culture) => value is not true;

    public object ConvertBack(object value, Type targetType, object parameter, System.Globalization.CultureInfo culture) => value is not true;
}

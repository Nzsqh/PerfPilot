using System.Windows;
using PerfPilot.Core.Localization;

namespace PerfPilot.App.Views;

public partial class ConfirmDialog : Window
{
    public ConfirmDialog(string title, string message, IReadOnlyList<string> details, bool danger, bool showCancel)
    {
        InitializeComponent();
        Title = title;
        TitleText.Text = title;
        MessageText.Text = message;
        DetailsList.ItemsSource = details;
        DetailsBox.Visibility = details.Count > 0 ? Visibility.Visible : Visibility.Collapsed;

        if (!showCancel)
        {
            CancelButton.Visibility = Visibility.Collapsed;
            OkButton.Content = Localizer.Instance["common.ok"];
        }

        if (danger)
        {
            OkButton.Style = (Style)FindResource("DangerButton");
        }

        MouseLeftButtonDown += (_, e) =>
        {
            if (e.ButtonState == System.Windows.Input.MouseButtonState.Pressed)
            {
                DragMove();
            }
        };
    }

    private void OnOk(object sender, RoutedEventArgs e) => DialogResult = true;

    private void OnCancel(object sender, RoutedEventArgs e) => DialogResult = false;
}

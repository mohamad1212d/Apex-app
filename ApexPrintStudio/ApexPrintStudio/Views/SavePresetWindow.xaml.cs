using System.Windows;
using ApexPrintStudio.Helpers;

namespace ApexPrintStudio.Views;

public partial class SavePresetWindow : Window
{
    public SavePresetWindow(bool isDarkTheme = true)
    {
        InitializeComponent();
        Loaded += (_, _) =>
        {
            WindowTitleBarHelper.ApplyTheme(this, isDarkTheme);
            PresetNameBox.Focus();
        };
    }

    public string PresetName { get; private set; } = string.Empty;

    private void OnSaveClicked(object sender, RoutedEventArgs e)
    {
        var name = PresetNameBox.Text.Trim();
        if (string.IsNullOrEmpty(name))
        {
            MessageBox.Show("Please enter a preset name.", "Apex Print Studio", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        PresetName = name;
        DialogResult = true;
    }
}

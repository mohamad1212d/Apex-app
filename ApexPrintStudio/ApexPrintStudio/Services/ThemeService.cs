using System.Windows;
using ApexPrintStudio.Helpers;
using ApexPrintStudio.Models;

namespace ApexPrintStudio.Services;

public sealed class ThemeService
{
    private const string DarkUri = "Themes/DarkTheme.xaml";
    private const string LightUri = "Themes/LightTheme.xaml";

    public AppThemeMode CurrentTheme { get; private set; } = AppThemeMode.Dark;

    public void ApplyTheme(AppThemeMode mode)
    {
        CurrentTheme = mode;
        var targetUri = new Uri(mode == AppThemeMode.Dark ? DarkUri : LightUri, UriKind.Relative);
        var dictionaries = Application.Current.Resources.MergedDictionaries;

        var existingTheme = dictionaries.FirstOrDefault(d =>
            d.Source is not null &&
            (d.Source.OriginalString.Contains("DarkTheme.xaml", StringComparison.OrdinalIgnoreCase) ||
             d.Source.OriginalString.Contains("LightTheme.xaml", StringComparison.OrdinalIgnoreCase)));

        var newDict = new ResourceDictionary { Source = targetUri };
        if (existingTheme is not null)
        {
            var idx = dictionaries.IndexOf(existingTheme);
            dictionaries[idx] = newDict;
        }
        else
        {
            dictionaries.Insert(0, newDict);
        }

        foreach (Window window in Application.Current.Windows)
        {
            WindowTitleBarHelper.ApplyTheme(window, mode == AppThemeMode.Dark);
        }
    }
}

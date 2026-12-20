using System.Windows;
using ApexPrintStudio.Helpers;
using ApexPrintStudio.ViewModels;

namespace ApexPrintStudio.Views;

public partial class PrintProgressWindow : Window
{
    public PrintProgressWindow(PrintProgressViewModel viewModel, bool isDarkTheme = true)
    {
        InitializeComponent();
        DataContext = viewModel;
        Loaded += (_, _) => WindowTitleBarHelper.ApplyTheme(this, isDarkTheme);
    }

    private void OnCloseClicked(object sender, RoutedEventArgs e) => Close();
}

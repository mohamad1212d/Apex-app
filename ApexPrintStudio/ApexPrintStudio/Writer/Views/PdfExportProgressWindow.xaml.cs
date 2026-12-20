using System.Windows;
using ApexPrintStudio.Helpers;
using ApexPrintStudio.Writer.Services;

namespace ApexPrintStudio.Writer.Views;

public partial class PdfExportProgressWindow : Window
{
    private readonly CancellationTokenSource _cts;
    private string? _outputPath;

    public PdfExportProgressWindow(CancellationTokenSource cts, bool isDarkTheme = true)
    {
        _cts = cts;
        InitializeComponent();
        Loaded += (_, _) => WindowTitleBarHelper.ApplyTheme(this, isDarkTheme);
    }

    public void UpdateProgress(int current, int total, string status)
    {
        StatusText.Text = status;
        ExportBar.Value = total > 0 ? Math.Clamp((double)current / total * 100.0, 0, 100) : 0;
    }

    public void SetCompleted(bool succeeded, string message, string? outputPath)
    {
        _outputPath = outputPath;
        StatusText.Text = message;
        ExportBar.Value = succeeded ? 100 : ExportBar.Value;
        CancelBtn.Visibility = Visibility.Collapsed;
        CloseBtn.Visibility = Visibility.Visible;
        if (succeeded && !string.IsNullOrWhiteSpace(outputPath))
            OpenBtn.Visibility = Visibility.Visible;
    }

    private void OnCancelClicked(object sender, RoutedEventArgs e)
    {
        if (!_cts.IsCancellationRequested)
        {
            StatusText.Text = "Canceling…";
            _cts.Cancel();
        }
    }

    private void OnOpenClicked(object sender, RoutedEventArgs e)
    {
        if (!string.IsNullOrWhiteSpace(_outputPath))
        {
            try { PdfExportService.OpenInDefaultViewer(_outputPath); } catch { }
        }
    }

    private void OnCloseClicked(object sender, RoutedEventArgs e) => Close();
}

using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using ApexPrintStudio.Helpers;
using ApexPrintStudio.Models;
using ApexPrintStudio.Services;
using ApexPrintStudio.ViewModels;

namespace ApexPrintStudio.Views;

public partial class MainWindow : Window
{
    private readonly MainViewModel _viewModel;
    private readonly ThemeService _themeService;
    private Point _dragStartPoint;
    private const string DragFormat = "ApexPrintStudio.ImageItem";

    public MainWindow(MainViewModel viewModel, ThemeService themeService)
    {
        _viewModel = viewModel;
        _themeService = themeService;
        InitializeComponent();
        DataContext = _viewModel;
        Loaded += (_, _) => WindowTitleBarHelper.ApplyTheme(this, _themeService.CurrentTheme == AppThemeMode.Dark);
    }

    private void OnWindowDragOver(object sender, DragEventArgs e)
    {
        if (e.Data.GetDataPresent(DataFormats.FileDrop))
        {
            e.Effects = DragDropEffects.Copy;
            e.Handled = true;
        }
    }

    private async void OnWindowDrop(object sender, DragEventArgs e)
    {
        if (e.Data.GetDataPresent(DataFormats.FileDrop) &&
            e.Data.GetData(DataFormats.FileDrop) is string[] files)
        {
            e.Handled = true;
            await _viewModel.ImportPathsAsync(files);
        }
    }

    private void OnQueueMouseDown(object sender, MouseButtonEventArgs e)
    {
        _dragStartPoint = e.GetPosition(null);
    }

    private void OnQueueMouseMove(object sender, MouseEventArgs e)
    {
        if (e.LeftButton != MouseButtonState.Pressed) return;
        var pos = e.GetPosition(null);
        var diff = _dragStartPoint - pos;

        if (Math.Abs(diff.X) <= SystemParameters.MinimumHorizontalDragDistance &&
            Math.Abs(diff.Y) <= SystemParameters.MinimumVerticalDragDistance)
        {
            return;
        }

        if (sender is not ListBox listBox) return;
        var listBoxItem = FindAncestor<ListBoxItem>((DependencyObject)e.OriginalSource);
        if (listBoxItem?.DataContext is not ImageItem item) return;

        var data = new DataObject(DragFormat, item);
        DragDrop.DoDragDrop(listBoxItem, data, DragDropEffects.Move);
    }

    private void OnQueueDragOver(object sender, DragEventArgs e)
    {
        if (e.Data.GetDataPresent(DragFormat))
        {
            e.Effects = DragDropEffects.Move;
            e.Handled = true;
        }
        else if (e.Data.GetDataPresent(DataFormats.FileDrop))
        {
            e.Effects = DragDropEffects.Copy;
            e.Handled = true;
        }
    }

    private async void OnQueueDrop(object sender, DragEventArgs e)
    {
        if (e.Data.GetDataPresent(DragFormat) &&
            e.Data.GetData(DragFormat) is ImageItem dragged)
        {
            e.Handled = true;
            var targetItem = FindAncestor<ListBoxItem>((DependencyObject)e.OriginalSource)?.DataContext as ImageItem;
            int oldIdx = _viewModel.Images.IndexOf(dragged);
            int newIdx = targetItem is not null ? _viewModel.Images.IndexOf(targetItem) : _viewModel.Images.Count - 1;
            _viewModel.MoveImage(oldIdx, newIdx);
            return;
        }

        if (e.Data.GetDataPresent(DataFormats.FileDrop) &&
            e.Data.GetData(DataFormats.FileDrop) is string[] files)
        {
            e.Handled = true;
            await _viewModel.ImportPathsAsync(files);
        }
    }

    private static T? FindAncestor<T>(DependencyObject? current) where T : DependencyObject
    {
        while (current is not null)
        {
            if (current is T match) return match;
            current = VisualTreeHelper.GetParent(current);
        }
        return null;
    }
}

using System.Windows.Input;
using ApexPrintStudio.Helpers;

namespace ApexPrintStudio.ViewModels;

public sealed class PrintProgressViewModel : ObservableObject
{
    private int _currentPage;
    private int _totalPages = 1;
    private string _statusMessage = "Preparing print job…";
    private bool _isCompleted;
    private bool _hasError;
    private readonly CancellationTokenSource _cts;

    public PrintProgressViewModel(CancellationTokenSource cts)
    {
        _cts = cts;
        CancelCommand = new RelayCommand(() =>
        {
            if (!_cts.IsCancellationRequested)
            {
                StatusMessage = "Canceling…";
                _cts.Cancel();
            }
        }, () => !IsCompleted && !_cts.IsCancellationRequested);
    }

    public int CurrentPage
    {
        get => _currentPage;
        set
        {
            if (SetProperty(ref _currentPage, value))
                OnPropertyChanged(nameof(ProgressPercent));
        }
    }

    public int TotalPages
    {
        get => _totalPages;
        set
        {
            if (SetProperty(ref _totalPages, Math.Max(1, value)))
                OnPropertyChanged(nameof(ProgressPercent));
        }
    }

    public double ProgressPercent => Math.Clamp((double)CurrentPage / TotalPages * 100.0, 0, 100);

    public string StatusMessage
    {
        get => _statusMessage;
        set => SetProperty(ref _statusMessage, value);
    }

    public bool IsCompleted
    {
        get => _isCompleted;
        set
        {
            if (SetProperty(ref _isCompleted, value))
                RelayCommand.RaiseCanExecuteChanged();
        }
    }

    public bool HasError
    {
        get => _hasError;
        set => SetProperty(ref _hasError, value);
    }

    public ICommand CancelCommand { get; }
}

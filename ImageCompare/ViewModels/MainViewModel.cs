using ImageCompare.Commands;
using ImageCompare.Models;
using ImageCompare.Services;
using System.Windows.Input;

namespace ImageCompare.ViewModels;

public sealed class MainViewModel : ObservableObject
{
    private const double AspectRatioWarningTolerance = 0.02;
    private readonly ImageLoaderService _imageLoader;
    private readonly ImageExportService _imageExporter;
    private readonly IUserDialogService _dialogs;
    private ImageDocument? _imageA;
    private ImageDocument? _imageB;
    private ComparisonMode _comparisonMode = ComparisonMode.Split;
    private double _splitPosition = 0.5;
    private double _fadeValue = 0.5;
    private double _zoom = 1;
    private double _panX;
    private double _panY;

    public MainViewModel()
        : this(new ImageLoaderService(), new ImageExportService(), new UserDialogService())
    {
    }

    internal MainViewModel(ImageLoaderService imageLoader, ImageExportService imageExporter, IUserDialogService dialogs)
    {
        _imageLoader = imageLoader;
        _imageExporter = imageExporter;
        _dialogs = dialogs;

        LoadImageACommand = new AsyncRelayCommand(() => SelectAndLoadAsync(true));
        LoadImageBCommand = new AsyncRelayCommand(() => SelectAndLoadAsync(false));
        SwapImagesCommand = new RelayCommand(SwapImages, () => ImageA is not null || ImageB is not null);
        SetSplitModeCommand = new RelayCommand(() => ComparisonMode = ComparisonMode.Split, () => HasBothImages);
        SetFadeModeCommand = new RelayCommand(() => ComparisonMode = ComparisonMode.Fade, () => HasBothImages);
        SetSideBySideModeCommand = new RelayCommand(() => ComparisonMode = ComparisonMode.SideBySide, () => HasBothImages);
        SwitchModeCommand = new RelayCommand(SwitchMode, () => HasBothImages);
        ResetViewCommand = new RelayCommand(ResetView, () => HasBothImages);
        ExportCommand = new AsyncRelayCommand(ExportAsync, () => HasBothImages);
    }

    public ImageDocument? ImageA
    {
        get => _imageA;
        private set
        {
            if (SetProperty(ref _imageA, value))
            {
                OnImagesChanged();
            }
        }
    }

    public ImageDocument? ImageB
    {
        get => _imageB;
        private set
        {
            if (SetProperty(ref _imageB, value))
            {
                OnImagesChanged();
            }
        }
    }

    public ComparisonMode ComparisonMode
    {
        get => _comparisonMode;
        set => SetProperty(ref _comparisonMode, value);
    }

    public double SplitPosition
    {
        get => _splitPosition;
        set => SetProperty(ref _splitPosition, Math.Clamp(value, 0, 1));
    }

    public double FadeValue
    {
        get => _fadeValue;
        set => SetProperty(ref _fadeValue, Math.Clamp(value, 0, 1));
    }

    public double Zoom
    {
        get => _zoom;
        set => SetProperty(ref _zoom, Math.Clamp(value, 0.25, 8));
    }

    public double PanX
    {
        get => _panX;
        set => SetProperty(ref _panX, value);
    }

    public double PanY
    {
        get => _panY;
        set => SetProperty(ref _panY, value);
    }

    public bool HasBothImages => ImageA is not null && ImageB is not null;

    public bool HasAspectRatioMismatch
    {
        get
        {
            if (!HasBothImages)
            {
                return false;
            }

            var ratioA = (double)ImageA!.PixelWidth / ImageA.PixelHeight;
            var ratioB = (double)ImageB!.PixelWidth / ImageB.PixelHeight;
            return Math.Abs(ratioA - ratioB) / ratioA > AspectRatioWarningTolerance;
        }
    }

    public ICommand LoadImageACommand { get; }
    public ICommand LoadImageBCommand { get; }
    public ICommand SwapImagesCommand { get; }
    public ICommand SetSplitModeCommand { get; }
    public ICommand SetFadeModeCommand { get; }
    public ICommand SetSideBySideModeCommand { get; }
    public ICommand SwitchModeCommand { get; }
    public ICommand ResetViewCommand { get; }
    public ICommand ExportCommand { get; }

    public async Task LoadImageFromPathAsync(bool isImageA, string filePath)
    {
        try
        {
            var image = await _imageLoader.LoadAsync(filePath);
            if (isImageA)
            {
                ImageA = image;
            }
            else
            {
                ImageB = image;
            }
        }
        catch (ImageLoadException exception)
        {
            _dialogs.ShowError(exception.Message);
        }
    }

    private async Task SelectAndLoadAsync(bool isImageA)
    {
        var filePath = _dialogs.SelectImageFile(isImageA ? "Load Image A" : "Load Image B");
        if (filePath is not null)
        {
            await LoadImageFromPathAsync(isImageA, filePath);
        }
    }

    private void SwapImages()
    {
        (_imageA, _imageB) = (_imageB, _imageA);
        OnPropertyChanged(nameof(ImageA));
        OnPropertyChanged(nameof(ImageB));
        OnImagesChanged();
    }

    private void SwitchMode() => ComparisonMode = ComparisonMode switch
    {
        ComparisonMode.Split => ComparisonMode.Fade,
        ComparisonMode.Fade => ComparisonMode.SideBySide,
        _ => ComparisonMode.Split
    };

    private void ResetView()
    {
        Zoom = 1;
        PanX = 0;
        PanY = 0;
    }

    private async Task ExportAsync()
    {
        if (ImageA is null || ImageB is null)
        {
            return;
        }

        var filePath = _dialogs.SelectExportFile();
        if (filePath is null)
        {
            return;
        }

        try
        {
            await _imageExporter.ExportAsync(
                filePath, ImageA, ImageB, ComparisonMode, SplitPosition, FadeValue, Zoom, PanX, PanY);
        }
        catch (ImageExportException exception)
        {
            _dialogs.ShowError(exception.Message);
        }
    }

    private void OnImagesChanged()
    {
        OnPropertyChanged(nameof(HasBothImages));
        OnPropertyChanged(nameof(HasAspectRatioMismatch));

        (SwapImagesCommand as RelayCommand)?.RaiseCanExecuteChanged();
        (SetSplitModeCommand as RelayCommand)?.RaiseCanExecuteChanged();
        (SetFadeModeCommand as RelayCommand)?.RaiseCanExecuteChanged();
        (SetSideBySideModeCommand as RelayCommand)?.RaiseCanExecuteChanged();
        (SwitchModeCommand as RelayCommand)?.RaiseCanExecuteChanged();
        (ResetViewCommand as RelayCommand)?.RaiseCanExecuteChanged();
        (ExportCommand as AsyncRelayCommand)?.RaiseCanExecuteChanged();
    }
}

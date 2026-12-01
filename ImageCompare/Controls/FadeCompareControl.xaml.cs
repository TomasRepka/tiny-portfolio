using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace ImageCompare.Controls;

public partial class FadeCompareControl : UserControl
{
    private bool _panning;
    private Point _previousPointer;

    public static readonly DependencyProperty ImageAProperty = DependencyProperty.Register(
        nameof(ImageA), typeof(ImageSource), typeof(FadeCompareControl),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsMeasure, OnVisualPropertyChanged));
    public static readonly DependencyProperty ImageBProperty = DependencyProperty.Register(
        nameof(ImageB), typeof(ImageSource), typeof(FadeCompareControl), new FrameworkPropertyMetadata(null, OnVisualPropertyChanged));
    public static readonly DependencyProperty FadeValueProperty = DependencyProperty.Register(
        nameof(FadeValue), typeof(double), typeof(FadeCompareControl),
        new FrameworkPropertyMetadata(0.5, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault, OnVisualPropertyChanged, CoerceUnitValue));
    public static readonly DependencyProperty ZoomProperty = DependencyProperty.Register(
        nameof(Zoom), typeof(double), typeof(FadeCompareControl),
        new FrameworkPropertyMetadata(1d, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault, OnVisualPropertyChanged, CoerceZoom));
    public static readonly DependencyProperty PanXProperty = DependencyProperty.Register(
        nameof(PanX), typeof(double), typeof(FadeCompareControl),
        new FrameworkPropertyMetadata(0d, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault, OnVisualPropertyChanged));
    public static readonly DependencyProperty PanYProperty = DependencyProperty.Register(
        nameof(PanY), typeof(double), typeof(FadeCompareControl),
        new FrameworkPropertyMetadata(0d, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault, OnVisualPropertyChanged));

    public FadeCompareControl()
    {
        InitializeComponent();
        Loaded += (_, _) => UpdateVisuals();
    }

    public ImageSource? ImageA { get => (ImageSource?)GetValue(ImageAProperty); set => SetValue(ImageAProperty, value); }
    public ImageSource? ImageB { get => (ImageSource?)GetValue(ImageBProperty); set => SetValue(ImageBProperty, value); }
    public double FadeValue { get => (double)GetValue(FadeValueProperty); set => SetValue(FadeValueProperty, value); }
    public double Zoom { get => (double)GetValue(ZoomProperty); set => SetValue(ZoomProperty, value); }
    public double PanX { get => (double)GetValue(PanXProperty); set => SetValue(PanXProperty, value); }
    public double PanY { get => (double)GetValue(PanYProperty); set => SetValue(PanYProperty, value); }

    private static object CoerceUnitValue(DependencyObject element, object value) => Math.Clamp((double)value, 0, 1);
    private static object CoerceZoom(DependencyObject element, object value) => Math.Clamp((double)value, 0.25, 8);
    private static void OnVisualPropertyChanged(DependencyObject element, DependencyPropertyChangedEventArgs args) =>
        ((FadeCompareControl)element).UpdateVisuals();

    private void Viewport_SizeChanged(object sender, SizeChangedEventArgs e) => UpdateVisuals();

    private void UpdateVisuals()
    {
        if (!IsLoaded || Surface is null)
        {
            return;
        }

        UpdateSurfaceSize();
        var width = Surface.Width;
        var height = Surface.Height;
        if (!double.IsFinite(width) || width <= 0 || !double.IsFinite(height) || height <= 0)
        {
            return;
        }

        ImageAElement.Opacity = 1 - FadeValue;
        ImageBElement.Opacity = FadeValue;
        var transform = new TransformGroup();
        transform.Children.Add(new ScaleTransform(Zoom, Zoom));
        transform.Children.Add(new TranslateTransform(PanX * width, PanY * height));
        ImageAElement.RenderTransform = transform;
        ImageBElement.RenderTransform = transform.Clone();
    }

    private void UpdateSurfaceSize()
    {
        var bitmap = ImageA as BitmapSource;
        if (bitmap is null || Viewport.ActualWidth <= 0 || Viewport.ActualHeight <= 0)
        {
            return;
        }

        var aspect = (double)bitmap.PixelWidth / bitmap.PixelHeight;
        var width = Math.Min(Viewport.ActualWidth, Viewport.ActualHeight * aspect);
        Surface.Width = width;
        Surface.Height = width / aspect;
    }

    private void Viewport_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        Focus();
        _panning = true;
        _previousPointer = e.GetPosition(Viewport);
        Mouse.Capture(Viewport);
        Cursor = Cursors.ScrollAll;
        e.Handled = true;
    }

    private void Viewport_MouseMove(object sender, MouseEventArgs e)
    {
        if (!_panning)
        {
            return;
        }

        var current = e.GetPosition(Viewport);
        if (Surface.ActualWidth > 0 && Surface.ActualHeight > 0)
        {
            PanX += (current.X - _previousPointer.X) / Surface.ActualWidth;
            PanY += (current.Y - _previousPointer.Y) / Surface.ActualHeight;
        }
        _previousPointer = current;
    }

    private void Viewport_MouseLeftButtonUp(object sender, MouseButtonEventArgs e) => EndPan();
    private void Viewport_MouseLeave(object sender, MouseEventArgs e)
    {
        if (e.LeftButton == MouseButtonState.Released)
        {
            EndPan();
        }
    }

    private void EndPan()
    {
        _panning = false;
        Mouse.Capture(null);
        Cursor = Cursors.Arrow;
    }

    private void Viewport_MouseWheel(object sender, MouseWheelEventArgs e)
    {
        Zoom *= e.Delta > 0 ? 1.12 : 1 / 1.12;
        e.Handled = true;
    }
}

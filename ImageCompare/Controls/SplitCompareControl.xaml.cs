using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;

namespace ImageCompare.Controls;

public partial class SplitCompareControl : UserControl
{
    private const double DividerHitWidth = 12;
    private bool _draggingDivider;
    private bool _panning;
    private Point _previousPointer;

    public static readonly DependencyProperty ImageAProperty = DependencyProperty.Register(
        nameof(ImageA), typeof(ImageSource), typeof(SplitCompareControl),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsMeasure, OnVisualPropertyChanged));

    public static readonly DependencyProperty ImageBProperty = DependencyProperty.Register(
        nameof(ImageB), typeof(ImageSource), typeof(SplitCompareControl),
        new FrameworkPropertyMetadata(null, OnVisualPropertyChanged));

    public static readonly DependencyProperty SplitPositionProperty = DependencyProperty.Register(
        nameof(SplitPosition), typeof(double), typeof(SplitCompareControl),
        new FrameworkPropertyMetadata(0.5, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault, OnVisualPropertyChanged, CoerceUnitValue));

    public static readonly DependencyProperty ZoomProperty = DependencyProperty.Register(
        nameof(Zoom), typeof(double), typeof(SplitCompareControl),
        new FrameworkPropertyMetadata(1d, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault, OnVisualPropertyChanged, CoerceZoom));

    public static readonly DependencyProperty PanXProperty = DependencyProperty.Register(
        nameof(PanX), typeof(double), typeof(SplitCompareControl),
        new FrameworkPropertyMetadata(0d, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault, OnVisualPropertyChanged));

    public static readonly DependencyProperty PanYProperty = DependencyProperty.Register(
        nameof(PanY), typeof(double), typeof(SplitCompareControl),
        new FrameworkPropertyMetadata(0d, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault, OnVisualPropertyChanged));

    public SplitCompareControl()
    {
        InitializeComponent();
        Loaded += (_, _) => UpdateVisuals();
    }

    public ImageSource? ImageA { get => (ImageSource?)GetValue(ImageAProperty); set => SetValue(ImageAProperty, value); }
    public ImageSource? ImageB { get => (ImageSource?)GetValue(ImageBProperty); set => SetValue(ImageBProperty, value); }
    public double SplitPosition { get => (double)GetValue(SplitPositionProperty); set => SetValue(SplitPositionProperty, value); }
    public double Zoom { get => (double)GetValue(ZoomProperty); set => SetValue(ZoomProperty, value); }
    public double PanX { get => (double)GetValue(PanXProperty); set => SetValue(PanXProperty, value); }
    public double PanY { get => (double)GetValue(PanYProperty); set => SetValue(PanYProperty, value); }

    private static object CoerceUnitValue(DependencyObject element, object value) => Math.Clamp((double)value, 0, 1);
    private static object CoerceZoom(DependencyObject element, object value) => Math.Clamp((double)value, 0.25, 8);

    private static void OnVisualPropertyChanged(DependencyObject element, DependencyPropertyChangedEventArgs args) =>
        ((SplitCompareControl)element).UpdateVisuals();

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

        var splitX = SplitPosition * width;
        LayerA.Clip = new RectangleGeometry(new Rect(0, 0, splitX, height));
        LayerB.Clip = new RectangleGeometry(new Rect(splitX, 0, width - splitX, height));
        Canvas.SetLeft(Divider, splitX - Divider.Width / 2);
        Divider.Height = height;
        Canvas.SetLeft(DividerHandle, splitX - DividerHandle.Width / 2);
        Canvas.SetTop(DividerHandle, (height - DividerHandle.Height) / 2);

        var transform = new TransformGroup();
        transform.Children.Add(new ScaleTransform(Zoom, Zoom));
        transform.Children.Add(new TranslateTransform(PanX * width, PanY * height));
        ImageAElement.RenderTransform = transform;
        ImageBElement.RenderTransform = transform.Clone();
    }

    private void UpdateSurfaceSize()
    {
        var availableWidth = Math.Max(0, Viewport.ActualWidth);
        var availableHeight = Math.Max(0, Viewport.ActualHeight);
        var bitmap = ImageA as BitmapSource;
        if (bitmap is null || availableWidth <= 0 || availableHeight <= 0)
        {
            return;
        }

        var aspect = (double)bitmap.PixelWidth / bitmap.PixelHeight;
        var width = Math.Min(availableWidth, availableHeight * aspect);
        Surface.Width = width;
        Surface.Height = width / aspect;
    }

    private void Viewport_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        Focus();
        var point = e.GetPosition(Surface);
        _previousPointer = e.GetPosition(Viewport);
        _draggingDivider = point.X >= 0 && point.X <= Surface.ActualWidth &&
                           Math.Abs(point.X - SplitPosition * Surface.ActualWidth) <= DividerHitWidth;
        _panning = !_draggingDivider;
        Mouse.Capture(Viewport);
        Cursor = _draggingDivider ? Cursors.SizeWE : Cursors.ScrollAll;
        e.Handled = true;
    }

    private void Viewport_MouseMove(object sender, MouseEventArgs e)
    {
        if (_draggingDivider)
        {
            var point = e.GetPosition(Surface);
            if (Surface.ActualWidth > 0)
            {
                SplitPosition = Math.Clamp(point.X / Surface.ActualWidth, 0, 1);
            }
            return;
        }

        if (_panning)
        {
            var current = e.GetPosition(Viewport);
            if (Surface.ActualWidth > 0 && Surface.ActualHeight > 0)
            {
                PanX += (current.X - _previousPointer.X) / Surface.ActualWidth;
                PanY += (current.Y - _previousPointer.Y) / Surface.ActualHeight;
            }
            _previousPointer = current;
            return;
        }

        var hover = e.GetPosition(Surface);
        Cursor = hover.X >= 0 && hover.X <= Surface.ActualWidth &&
                 Math.Abs(hover.X - SplitPosition * Surface.ActualWidth) <= DividerHitWidth
            ? Cursors.SizeWE
            : Cursors.Arrow;
    }

    private void Viewport_MouseLeftButtonUp(object sender, MouseButtonEventArgs e) => EndDrag();
    private void Viewport_MouseLeave(object sender, MouseEventArgs e)
    {
        if (e.LeftButton == MouseButtonState.Released)
        {
            EndDrag();
        }
    }

    private void EndDrag()
    {
        _draggingDivider = false;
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

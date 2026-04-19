using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.Platform.Storage;

namespace AvaloniaMemoryImageViewer;

public partial class MainWindow : Window
{
    private static readonly LogScope Logger = AppLogger.ForContext<MainWindow>();
    private const int DragOverscanPixels = 128;

    private readonly ImageViewportRenderer _renderer = new();
    private Point? _lastPointerPoint;
    private Vector _pendingDragOffset;
    private Point? _analysisStartPoint;
    private Point? _analysisEndPoint;
    private LineProfileWindow? _lineProfileWindow;
    private RoiStatisticsWindow? _roiStatisticsWindow;
    private HistogramWindow? _histogramWindow;
    private AnalysisInteractionMode _analysisMode;
    private bool _pixelInspectorEnabled = true;
    private string _pixelInspectorText = string.Empty;
    private string? _statusOverrideText;
    private bool _renderQueued;
    private bool _renderInProgress;
    private bool _renderDirty;
    private double _pendingPreviewScale = 1.0;
    private DispatcherTimer? _deferredRenderTimer;

    private CheckBox _normalizeCheckBox = null!;
    private CheckBox _pseudoColorCheckBox = null!;
    private ComboBox _pseudoColorComboBox = null!;
    private Slider _brightnessSlider = null!;
    private Slider _contrastSlider = null!;
    private TextBlock _brightnessValueText = null!;
    private TextBlock _contrastValueText = null!;
    private Border _viewerHost = null!;
    private Image _viewerImage = null!;
    private Canvas _viewerOverlay = null!;
    private Border _lineProfileOverlay = null!;
    private Border _roiOverlay = null!;
    private TextBlock _statusTextBlock = null!;
    private MenuItem _lineProfileMenuItem = null!;
    private MenuItem _roiStatisticsMenuItem = null!;
    private MenuItem _histogramMenuItem = null!;
    private MenuItem _pixelInspectorMenuItem = null!;

    public MainWindow()
    {
        InitializeComponent();
        BindControls();
        Logger.Information("MainWindow initialized");
        UpdateStatus();
    }

    protected override void OnClosed(EventArgs e)
    {
        _lineProfileWindow?.Close();
        _roiStatisticsWindow?.Close();
        _histogramWindow?.Close();
        _renderer.Dispose();
        base.OnClosed(e);
    }

    private void InitializeComponent()
    {
        AvaloniaXamlLoader.Load(this);
    }

    private void BindControls()
    {
        _normalizeCheckBox = GetRequiredControl<CheckBox>("NormalizeCheckBox");
        _pseudoColorCheckBox = GetRequiredControl<CheckBox>("PseudoColorCheckBox");
        _pseudoColorComboBox = GetRequiredControl<ComboBox>("PseudoColorComboBox");
        _brightnessSlider = GetRequiredControl<Slider>("BrightnessSlider");
        _contrastSlider = GetRequiredControl<Slider>("ContrastSlider");
        _brightnessValueText = GetRequiredControl<TextBlock>("BrightnessValueText");
        _contrastValueText = GetRequiredControl<TextBlock>("ContrastValueText");
        _viewerHost = GetRequiredControl<Border>("ViewerHost");
        _viewerImage = GetRequiredControl<Image>("ViewerImage");
        _viewerOverlay = GetRequiredControl<Canvas>("ViewerOverlay");
        _lineProfileOverlay = GetRequiredControl<Border>("LineProfileOverlay");
        _roiOverlay = GetRequiredControl<Border>("RoiOverlay");
        _statusTextBlock = GetRequiredControl<TextBlock>("StatusTextBlock");
        _lineProfileMenuItem = GetRequiredControl<MenuItem>("LineProfileMenuItem");
        _roiStatisticsMenuItem = GetRequiredControl<MenuItem>("RoiStatisticsMenuItem");
        _histogramMenuItem = GetRequiredControl<MenuItem>("HistogramMenuItem");
        _pixelInspectorMenuItem = GetRequiredControl<MenuItem>("PixelInspectorMenuItem");
        _viewerImage.RenderTransformOrigin = new RelativePoint(0.5, 0.5, RelativeUnit.Relative);
        _viewerImage.RenderTransform = new TransformGroup
        {
            Children =
            {
                new ScaleTransform(),
                new TranslateTransform()
            }
        };

        _pseudoColorComboBox.SelectionChanged += PseudoColorComboBox_OnSelectionChanged;
    }

    private T GetRequiredControl<T>(string name) where T : Control
    {
        T? control = this.FindControl<T>(name);
        if (control is null)
        {
            InvalidOperationException ex = new($"Required control '{name}' was not found.");
            Logger.Error(ex, "Control binding failed");
            throw ex;
        }

        return control;
    }

    private async void OpenMenuItem_OnClick(object? sender, RoutedEventArgs e)
    {
        await OpenImageCoreAsync(
            "Select grayscale image file",
            [new FilePickerFileType("Grayscale images") { Patterns = ["*.raw", "*.png", "*.tif", "*.tiff"] }, FilePickerFileTypes.All],
            static (renderer, path) => renderer.LoadImage(path));
    }

    private async void OpenColorMenuItem_OnClick(object? sender, RoutedEventArgs e)
    {
        await OpenImageCoreAsync(
            "Select color image file",
            [new FilePickerFileType("Color images") { Patterns = ["*.png", "*.jpg", "*.jpeg", "*.tif", "*.tiff"] }, FilePickerFileTypes.All],
            static (renderer, path) => renderer.LoadColorImage(path));
    }

    private void ZoomInButton_OnClick(object? sender, RoutedEventArgs e)
    {
        if (!_renderer.HasImage)
            return;

        _renderer.Zoom(1.2);
        RequestRender();
    }

    private void ZoomOutButton_OnClick(object? sender, RoutedEventArgs e)
    {
        if (!_renderer.HasImage)
            return;

        _renderer.Zoom(1.0 / 1.2);
        RequestRender();
    }

    private void FitButton_OnClick(object? sender, RoutedEventArgs e)
    {
        if (!_renderer.HasImage)
            return;

        int width = Math.Max(1, (int)Math.Round(_viewerHost.Bounds.Width));
        int height = Math.Max(1, (int)Math.Round(_viewerHost.Bounds.Height));
        _renderer.FitToViewport(width, height);
        RequestRender();
    }

    private void ActualSizeButton_OnClick(object? sender, RoutedEventArgs e)
    {
        if (!_renderer.HasImage)
            return;

        _renderer.ShowActualPixels();
        RequestRender();
    }

    private void ResetButton_OnClick(object? sender, RoutedEventArgs e)
    {
        if (!_renderer.HasImage)
            return;

        _renderer.Reset();
        SyncControlsFromState();
        RequestRender();
    }

    private void RotateLeftButton_OnClick(object? sender, RoutedEventArgs e)
    {
        if (!_renderer.HasImage)
            return;

        _renderer.RotateCounterClockwise();
        RequestRender();
    }

    private void RotateRightButton_OnClick(object? sender, RoutedEventArgs e)
    {
        if (!_renderer.HasImage)
            return;

        _renderer.RotateClockwise();
        RequestRender();
    }

    private void FlipHorizontalButton_OnClick(object? sender, RoutedEventArgs e)
    {
        if (!_renderer.HasImage)
            return;

        _renderer.ToggleFlipHorizontal();
        RequestRender();
    }

    private void FlipVerticalButton_OnClick(object? sender, RoutedEventArgs e)
    {
        if (!_renderer.HasImage)
            return;

        _renderer.ToggleFlipVertical();
        RequestRender();
    }

    private void NormalizeCheckBox_OnChanged(object? sender, RoutedEventArgs e)
    {
        _renderer.State.Normalize = _normalizeCheckBox.IsChecked ?? false;
        if (_renderer.HasImage)
        {
            RequestRender();
        }
    }

    private void BrightnessSlider_OnValueChanged(object? sender, RangeBaseValueChangedEventArgs e)
    {
        if (!_renderer.HasImage)
        {
            _brightnessValueText.Text = ((int)Math.Round(e.NewValue)).ToString();
            return;
        }

        _renderer.State.Brightness = e.NewValue;
        _brightnessValueText.Text = ((int)Math.Round(e.NewValue)).ToString();
        RequestRender();
    }

    private void ContrastSlider_OnValueChanged(object? sender, RangeBaseValueChangedEventArgs e)
    {
        if (!_renderer.HasImage)
        {
            _contrastValueText.Text = ((int)Math.Round(e.NewValue)).ToString();
            return;
        }

        _renderer.State.Contrast = e.NewValue;
        _contrastValueText.Text = ((int)Math.Round(e.NewValue)).ToString();
        RequestRender();
    }

    private void PseudoColorCheckBox_OnChanged(object? sender, RoutedEventArgs e)
    {
        _renderer.State.EnablePseudoColor = _pseudoColorCheckBox.IsChecked ?? false;
        if (_renderer.HasImage)
        {
            RequestRender();
        }
    }

    private void PseudoColorComboBox_OnSelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        ComboBox comboBox = sender as ComboBox ?? _pseudoColorComboBox;

        _renderer.State.PseudoColorMapType = comboBox.SelectedIndex switch
        {
            6 => PseudoColorMapType.Cividis,
            5 => PseudoColorMapType.Magma,
            4 => PseudoColorMapType.Inferno,
            3 => PseudoColorMapType.Viridis,
            2 => PseudoColorMapType.Turbo,
            1 => PseudoColorMapType.Hsv,
            _ => PseudoColorMapType.Jet
        };

        if (_renderer.HasImage)
        {
            RequestRender();
        }
    }

    private void ViewerHost_OnSizeChanged(object? sender, SizeChangedEventArgs e)
    {
        _viewerOverlay.Width = e.NewSize.Width;
        _viewerOverlay.Height = e.NewSize.Height;

        if (_renderer.HasImage)
        {
            RequestRender();
        }
    }

    private void ViewerHost_OnPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        Point currentPoint = e.GetPosition(_viewerHost);
        if (_analysisMode is AnalysisInteractionMode.LineProfile or AnalysisInteractionMode.RoiStatistics or AnalysisInteractionMode.Histogram)
        {
            _analysisStartPoint = currentPoint;
            _analysisEndPoint = currentPoint;
            UpdateAnalysisOverlay();
            UpdatePixelInspector(currentPoint);
            return;
        }

        _lastPointerPoint = currentPoint;
        UpdatePixelInspector(currentPoint);
    }

    private void ViewerHost_OnPointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        Point currentPoint = e.GetPosition(_viewerHost);

        if (_analysisMode == AnalysisInteractionMode.LineProfile)
        {
            if (_analysisStartPoint is not null && _analysisEndPoint is not null)
            {
                ShowLineProfileWindow();
                RefreshLineProfile();
            }

            UpdatePixelInspector(currentPoint);
            return;
        }

        if (_analysisMode == AnalysisInteractionMode.RoiStatistics)
        {
            if (_analysisStartPoint is not null && _analysisEndPoint is not null)
            {
                ShowRoiStatisticsWindow();
                RefreshRoiStatistics();
            }

            UpdatePixelInspector(currentPoint);
            return;
        }

        if (_analysisMode == AnalysisInteractionMode.Histogram)
        {
            if (_analysisStartPoint is not null && _analysisEndPoint is not null)
            {
                ShowHistogramWindow();
                RefreshHistogram();
            }

            UpdatePixelInspector(currentPoint);
            return;
        }

        CommitPendingDrag();
        _lastPointerPoint = null;
        UpdatePixelInspector(currentPoint);
    }

    private void ViewerHost_OnPointerMoved(object? sender, PointerEventArgs e)
    {
        Point current = e.GetPosition(_viewerHost);

        if (_analysisMode is AnalysisInteractionMode.LineProfile or AnalysisInteractionMode.RoiStatistics or AnalysisInteractionMode.Histogram)
        {
            if (_analysisStartPoint is not null && e.GetCurrentPoint(_viewerHost).Properties.IsLeftButtonPressed)
            {
                _analysisEndPoint = current;
                UpdateAnalysisOverlay();
            }

            UpdatePixelInspector(current);
            return;
        }

        if (_renderer.HasImage && _lastPointerPoint is not null && e.GetCurrentPoint(_viewerHost).Properties.IsLeftButtonPressed)
        {
            Vector delta = current - _lastPointerPoint.Value;
            _lastPointerPoint = current;

            _pendingDragOffset += delta;
            ApplyPreviewOffset();

            if (IsPreviewOffsetOutOfRange())
            {
                CommitPendingDrag();
            }
        }

        UpdatePixelInspector(current);
    }

    private void ViewerHost_OnPointerWheelChanged(object? sender, PointerWheelEventArgs e)
    {
        if (!_renderer.HasImage)
            return;

        double factor = e.Delta.Y > 0 ? 1.2 : 1.0 / 1.2;
        _renderer.Zoom(factor);
        _pendingPreviewScale = Math.Clamp(_pendingPreviewScale * factor, 0.05, 64.0);
        ApplyPreviewTransform();
        ScheduleDeferredRender();
    }

    private void ScheduleDeferredRender()
    {
        _deferredRenderTimer ??= new DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(90)
        };

        _deferredRenderTimer.Stop();
        _deferredRenderTimer.Tick -= DeferredRenderTimer_OnTick;
        _deferredRenderTimer.Tick += DeferredRenderTimer_OnTick;
        _deferredRenderTimer.Start();
    }

    private void DeferredRenderTimer_OnTick(object? sender, EventArgs e)
    {
        if (_deferredRenderTimer is not null)
        {
            _deferredRenderTimer.Stop();
            _deferredRenderTimer.Tick -= DeferredRenderTimer_OnTick;
        }

        RequestRender();
    }

    private void RequestRender()
    {
        if (!_renderer.HasImage)
        {
            UpdateStatus();
            return;
        }

        _renderDirty = true;
        if (_renderQueued || _renderInProgress)
            return;

        _renderQueued = true;
        Dispatcher.UIThread.Post(ProcessRenderQueue, DispatcherPriority.Background);
    }

    private void ProcessRenderQueue()
    {
        _renderQueued = false;

        if (_renderInProgress || !_renderDirty || !_renderer.HasImage)
            return;

        _renderInProgress = true;
        try
        {
            do
            {
                _renderDirty = false;
                RenderToViewportCore();
            }
            while (_renderDirty);
        }
        finally
        {
            _renderInProgress = false;

            if (_renderDirty && !_renderQueued)
            {
                _renderQueued = true;
                Dispatcher.UIThread.Post(ProcessRenderQueue, DispatcherPriority.Background);
            }
        }
    }

    private void RenderToViewport()
    {
        if (!_renderer.HasImage)
        {
            UpdateStatus();
            return;
        }

        _renderDirty = false;
        RenderToViewportCore();
    }

    private void RenderToViewportCore()
    {
        FlushPendingDragToRenderer();

        int width = Math.Max(1, (int)Math.Round(_viewerHost.Bounds.Width));
        int height = Math.Max(1, (int)Math.Round(_viewerHost.Bounds.Height));
        int renderWidth = width + (DragOverscanPixels * 2);
        int renderHeight = height + (DragOverscanPixels * 2);

        try
        {
            _viewerImage.Source = _renderer.Render(renderWidth, renderHeight);
            _viewerImage.Width = renderWidth;
            _viewerImage.Height = renderHeight;
            _pendingPreviewScale = 1.0;
            ApplyPreviewTransform();
            UpdateAnalysisOverlay();
            UpdateStatus();
        }
        catch (Exception ex)
        {
            Logger.Error(ex, "Render failed");
            _statusTextBlock.Text = $"Render failed: {ex.Message}";
        }
    }

    private void CommitPendingDrag()
    {
        if (_pendingDragOffset.Length <= 0.01)
        {
            ResetPreviewOffset();
            return;
        }

        FlushPendingDragToRenderer();
        RenderToViewport();
    }

    private void FlushPendingDragToRenderer()
    {
        if (_pendingDragOffset.Length <= 0.01)
        {
            ResetPreviewOffset();
            return;
        }

        Vector commitOffset = _pendingDragOffset;
        _pendingDragOffset = default;
        _renderer.Pan(commitOffset.X, commitOffset.Y);
        ApplyPreviewTransform();
    }

    private void ApplyPreviewTransform()
    {
        if (_viewerImage.RenderTransform is TransformGroup transformGroup &&
            transformGroup.Children.Count >= 2 &&
            transformGroup.Children[0] is ScaleTransform scale &&
            transformGroup.Children[1] is TranslateTransform translate)
        {
            scale.ScaleX = _pendingPreviewScale;
            scale.ScaleY = _pendingPreviewScale;
            translate.X = _pendingDragOffset.X;
            translate.Y = _pendingDragOffset.Y;
        }
    }

    private void ApplyPreviewOffset()
    {
        ApplyPreviewTransform();
    }

    private void ResetPreviewOffset()
    {
        _pendingDragOffset = default;
        ApplyPreviewTransform();
    }

    private bool IsPreviewOffsetOutOfRange()
    {
        return Math.Abs(_pendingDragOffset.X) >= DragOverscanPixels ||
               Math.Abs(_pendingDragOffset.Y) >= DragOverscanPixels;
    }

    private void SyncControlsFromState()
    {
        _brightnessSlider.Value = _renderer.State.Brightness;
        _contrastSlider.Value = _renderer.State.Contrast;
        _normalizeCheckBox.IsChecked = _renderer.State.Normalize;
        _pseudoColorCheckBox.IsChecked = _renderer.State.EnablePseudoColor;
        _lineProfileMenuItem.Header = GetCheckedMenuHeader("Line Profile", _analysisMode == AnalysisInteractionMode.LineProfile);
        _roiStatisticsMenuItem.Header = GetCheckedMenuHeader("ROI Statistics", _analysisMode == AnalysisInteractionMode.RoiStatistics);
        _histogramMenuItem.Header = GetCheckedMenuHeader("Histogram", _analysisMode == AnalysisInteractionMode.Histogram);
        _pixelInspectorMenuItem.Header = GetCheckedMenuHeader("Pixel Inspector", _pixelInspectorEnabled);
        _pseudoColorComboBox.SelectedIndex = _renderer.State.PseudoColorMapType switch
        {
            PseudoColorMapType.Hsv => 1,
            PseudoColorMapType.Turbo => 2,
            PseudoColorMapType.Viridis => 3,
            PseudoColorMapType.Inferno => 4,
            PseudoColorMapType.Magma => 5,
            PseudoColorMapType.Cividis => 6,
            _ => 0
        };
        _brightnessValueText.Text = ((int)Math.Round(_renderer.State.Brightness)).ToString();
        _contrastValueText.Text = ((int)Math.Round(_renderer.State.Contrast)).ToString();
        UpdateUiForImageMode();
    }

    private void UpdateStatus()
    {
        SyncControlsFromState();

        string modeText = _analysisMode switch
        {
            AnalysisInteractionMode.LineProfile => " | Mode Line Profile",
            AnalysisInteractionMode.RoiStatistics => " | Mode ROI Statistics",
            AnalysisInteractionMode.Histogram => " | Mode Histogram",
            _ => string.Empty
        };
        string inspectorText = string.IsNullOrEmpty(_pixelInspectorText) ? string.Empty : $" | {_pixelInspectorText}";
        _statusTextBlock.Text = _statusOverrideText ?? _renderer.GetStatusText() + modeText + inspectorText;
    }

    private void RenderIfPossible()
    {
        if (_renderer.HasImage)
        {
            RequestRender();
        }
        else
        {
            UpdateStatus();
        }
    }

    private static string GetCheckedMenuHeader(string title, bool enabled)
    {
        return enabled ? $"[x] {title}" : $"[ ] {title}";
    }

    private void LineProfileMenuItem_OnClick(object? sender, RoutedEventArgs e)
    {
        ToggleAnalysisMode(AnalysisInteractionMode.LineProfile);
    }

    private void RoiStatisticsMenuItem_OnClick(object? sender, RoutedEventArgs e)
    {
        ToggleAnalysisMode(AnalysisInteractionMode.RoiStatistics);
    }

    private void HistogramMenuItem_OnClick(object? sender, RoutedEventArgs e)
    {
        ToggleAnalysisMode(AnalysisInteractionMode.Histogram);
    }

    private void PixelInspectorMenuItem_OnClick(object? sender, RoutedEventArgs e)
    {
        _pixelInspectorEnabled = !_pixelInspectorEnabled;
        if (!_pixelInspectorEnabled)
        {
            _pixelInspectorText = string.Empty;
        }

        UpdateStatus();
    }

    private void ToggleAnalysisMode(AnalysisInteractionMode mode)
    {
        _analysisMode = _analysisMode == mode ? AnalysisInteractionMode.None : mode;
        ClearAnalysisSelection();
        UpdateStatus();
    }

    private void ClearAnalysisSelection()
    {
        _analysisStartPoint = null;
        _analysisEndPoint = null;
        UpdateAnalysisOverlay();
    }

    private void ShowLineProfileWindow()
    {
        if (_lineProfileWindow is not null)
        {
            _lineProfileWindow.Activate();
            return;
        }

        _lineProfileWindow = new LineProfileWindow();
        _lineProfileWindow.SampleStageChanged += _ => RefreshLineProfile();
        _lineProfileWindow.Closed += (_, _) => _lineProfileWindow = null;
        _lineProfileWindow.Show(this);
    }

    private void RefreshLineProfile()
    {
        if (_lineProfileWindow is null || _analysisStartPoint is null || _analysisEndPoint is null || !_renderer.HasImage)
            return;

        int width = Math.Max(1, (int)Math.Round(_viewerHost.Bounds.Width));
        int height = Math.Max(1, (int)Math.Round(_viewerHost.Bounds.Height));
        LineProfileSampleResult result = _renderer.SampleLineProfile(
            _analysisStartPoint.Value,
            _analysisEndPoint.Value,
            _lineProfileWindow.SelectedStage,
            width,
            height,
            DragOverscanPixels);
        _lineProfileWindow.UpdateProfile(result);
    }

    private void ShowRoiStatisticsWindow()
    {
        if (_roiStatisticsWindow is not null)
        {
            _roiStatisticsWindow.Activate();
            return;
        }

        _roiStatisticsWindow = new RoiStatisticsWindow();
        _roiStatisticsWindow.SampleStageChanged += _ => RefreshRoiStatistics();
        _roiStatisticsWindow.Closed += (_, _) => _roiStatisticsWindow = null;
        _roiStatisticsWindow.Show(this);
    }

    private void RefreshRoiStatistics()
    {
        if (_roiStatisticsWindow is null || _analysisStartPoint is null || _analysisEndPoint is null || !_renderer.HasImage)
            return;

        int width = Math.Max(1, (int)Math.Round(_viewerHost.Bounds.Width));
        int height = Math.Max(1, (int)Math.Round(_viewerHost.Bounds.Height));
        RoiStatisticsResult result = _renderer.SampleRectangleStatistics(
            _analysisStartPoint.Value,
            _analysisEndPoint.Value,
            _roiStatisticsWindow.SelectedStage,
            width,
            height,
            DragOverscanPixels);
        _roiStatisticsWindow.UpdateStatistics(result);
    }

    private void ShowHistogramWindow()
    {
        if (_histogramWindow is not null)
        {
            _histogramWindow.Activate();
            return;
        }

        _histogramWindow = new HistogramWindow();
        _histogramWindow.SampleStageChanged += _ => RefreshHistogram();
        _histogramWindow.Closed += (_, _) => _histogramWindow = null;
        _histogramWindow.Show(this);
    }

    private void RefreshHistogram()
    {
        if (_histogramWindow is null || _analysisStartPoint is null || _analysisEndPoint is null || !_renderer.HasImage)
            return;

        int width = Math.Max(1, (int)Math.Round(_viewerHost.Bounds.Width));
        int height = Math.Max(1, (int)Math.Round(_viewerHost.Bounds.Height));
        HistogramResult result = _renderer.SampleHistogram(
            _analysisStartPoint.Value,
            _analysisEndPoint.Value,
            _histogramWindow.SelectedStage,
            width,
            height,
            DragOverscanPixels);
        _histogramWindow.UpdateHistogram(result);
    }

    private void UpdateAnalysisOverlay()
    {
        UpdateLineProfileOverlay();
        UpdateRoiOverlay();
    }

    private void UpdateLineProfileOverlay()
    {
        if (_analysisMode != AnalysisInteractionMode.LineProfile ||
            _analysisStartPoint is null ||
            _analysisEndPoint is null)
        {
            _lineProfileOverlay.IsVisible = false;
            return;
        }

        Point start = _analysisStartPoint.Value;
        Point end = _analysisEndPoint.Value;
        double dx = end.X - start.X;
        double dy = end.Y - start.Y;
        double length = Math.Sqrt((dx * dx) + (dy * dy));

        _lineProfileOverlay.Width = Math.Max(1, length);
        Canvas.SetLeft(_lineProfileOverlay, start.X);
        Canvas.SetTop(_lineProfileOverlay, start.Y - 1);
        _lineProfileOverlay.RenderTransform = new RotateTransform(Math.Atan2(dy, dx) * 180.0 / Math.PI);
        _lineProfileOverlay.IsVisible = true;
    }

    private void UpdateRoiOverlay()
    {
        if (_analysisMode is not (AnalysisInteractionMode.RoiStatistics or AnalysisInteractionMode.Histogram) ||
            _analysisStartPoint is null ||
            _analysisEndPoint is null)
        {
            _roiOverlay.IsVisible = false;
            return;
        }

        Point start = _analysisStartPoint.Value;
        Point end = _analysisEndPoint.Value;
        double left = Math.Min(start.X, end.X);
        double top = Math.Min(start.Y, end.Y);
        double width = Math.Abs(end.X - start.X);
        double height = Math.Abs(end.Y - start.Y);

        Canvas.SetLeft(_roiOverlay, left);
        Canvas.SetTop(_roiOverlay, top);
        _roiOverlay.Width = Math.Max(1, width);
        _roiOverlay.Height = Math.Max(1, height);
        _roiOverlay.IsVisible = true;
    }

    private void UpdatePixelInspector(Point hostPoint)
    {
        if (!_pixelInspectorEnabled || !_renderer.HasImage)
        {
            _pixelInspectorText = string.Empty;
            UpdateStatus();
            return;
        }

        int width = Math.Max(1, (int)Math.Round(_viewerHost.Bounds.Width));
        int height = Math.Max(1, (int)Math.Round(_viewerHost.Bounds.Height));
        Point samplePoint = new(hostPoint.X - _pendingDragOffset.X, hostPoint.Y - _pendingDragOffset.Y);
        PixelInspectorResult? result = _renderer.InspectPixel(samplePoint, width, height, DragOverscanPixels);
        _pixelInspectorText = result is null
            ? string.Empty
            : $"Pixel ({result.X}, {result.Y}) Raw {result.RawText} Display {result.DisplayText}";
        UpdateStatus();
    }

    private async Task OpenImageCoreAsync(
        string title,
        IReadOnlyList<FilePickerFileType> fileTypes,
        Action<ImageViewportRenderer, string> loadAction)
    {
        if (StorageProvider is null)
            return;

        IReadOnlyList<IStorageFile> files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = title,
            AllowMultiple = false,
            FileTypeFilter = fileTypes
        });

        IStorageFile? file = files.FirstOrDefault();
        if (file?.Path is null)
            return;

        try
        {
            loadAction(_renderer, file.Path.LocalPath);
            _statusOverrideText = null;
            if (_renderer.IsColorImage && _analysisMode == AnalysisInteractionMode.LineProfile)
            {
                RefreshLineProfile();
            }

            ClearAnalysisSelection();
            SyncControlsFromState();
            RenderToViewport();
            Logger.Information("Loaded image {FilePath}", file.Path.LocalPath);
        }
        catch (Exception ex)
        {
            Logger.Error(ex, "Open image failed");
            _statusOverrideText = $"Open failed: {ex.Message}";
            UpdateStatus();
        }
    }

    private void UpdateUiForImageMode()
    {
        bool isColor = _renderer.IsColorImage;

        _normalizeCheckBox.IsEnabled = !isColor;
        _pseudoColorCheckBox.IsEnabled = !isColor;
        _pseudoColorComboBox.IsEnabled = !isColor;
    }
}

using System.IO;
using Common.Analysis;
using System.Net.Http;
using System.Net.Http.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace WpfRemoteImageViewer;

public partial class BigImageViewerControl : UserControl
{
    private readonly HttpClient _http = new();
    private readonly string _backendBaseUrl = ViewerClientSettings.Current.BackendBaseUrl;
    private readonly ViewerState state = new();
    private readonly DispatcherTimer _requestTimer;
    private readonly DispatcherTimer _pixelInspectorTimer;

    private Guid _imageId;
    private bool _imageLoaded;
    private bool _isInitialized;
    private bool _isRequesting;
    private bool _pendingReload;
    private int _reloadVersion;
    private CancellationTokenSource? _requestCts;
    private CancellationTokenSource? _pixelInspectorCts;

    private double _offsetX;
    private double _offsetY;
    private double _previewScale = 1.0;
    private Point _previewScaleCenter;

    private bool dragging;
    private Point lastMouse;

    private AnalysisInteractionMode _analysisMode;
    private bool _pixelInspectorEnabled = true;
    private Point? _pendingPixelInspectorPoint;
    private Point? _analysisStart;
    private Point? _analysisEnd;

    private LineProfileWindow? _lineProfileWindow;
    private RoiStatisticsWindow? _roiStatisticsWindow;
    private HistogramWindow? _histogramWindow;

    public event EventHandler<ViewerPixelInfoEventArgs>? PixelInfoChanged;

    public BigImageViewerControl()
    {
        InitializeComponent();

        _requestTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(120)
        };
        _requestTimer.Tick += async (_, __) =>
        {
            _requestTimer.Stop();
            await RequestBufferAsync();
        };
        // Coalesce pointer-move sampling so pixel inspection does not flood the backend.
        _pixelInspectorTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(80)
        };
        _pixelInspectorTimer.Tick += async (_, __) =>
        {
            _pixelInspectorTimer.Stop();
            await ProcessPendingPixelInspectorAsync();
        };

        Loaded += OnLoaded;
        SizeChanged += OnSizeChanged;
        Unloaded += OnUnloaded;

        Viewport.MouseDown += OnMouseDown;
        Viewport.MouseUp += OnMouseUp;
        Viewport.MouseMove += OnMouseMove;
        Viewport.MouseWheel += OnMouseWheel;
    }

    private void UserControl_Loaded(object sender, RoutedEventArgs e)
    {
    }

    public async Task LoadImage(Guid imageId)
    {
        _imageId = imageId;
        _imageLoaded = false;

        EnsureViewSize();
        if (state.ViewWidth <= 0 || state.ViewHeight <= 0)
            return;

        state.Scale = 1.0;
        state.CenterX = 0;
        state.CenterY = 0;
        state.Rotation = NormalizeRotation(state.Rotation);

        RebuildBufferBitmap();
        ResetVisualOffsetToCenter();

        await RequestBufferAsync();
        _imageLoaded = true;
        ClearAnalysisSelection();
    }

    public void ZoomIn() => Zoom(1.2);

    public void ZoomOut() => Zoom(1.0 / 1.2);

    public void RotateClockwise90() => Rotate(90);

    public void RotateCounterClockwise90() => Rotate(-90);

    public void SetFlip(bool flipX, bool flipY)
    {
        if (state.FlipX == flipX && state.FlipY == flipY)
            return;

        state.FlipX = flipX;
        state.FlipY = flipY;
        ResetVisualOffsetToCenter();
        TriggerReload();
    }

    public void ResetView()
    {
        state.Scale = 1.0;
        state.CenterX = 0;
        state.CenterY = 0;
        ResetVisualOffsetToCenter();
        TriggerReload();
        ClearAnalysisSelection();
    }

    public void SetBrightness(double brightness)
    {
        state.Brightness = brightness;
        TriggerReload();
    }

    public void SetContrast(double contrast)
    {
        state.Contrast = contrast;
        TriggerReload();
    }

    public void SetNormalize(bool enabled)
    {
        if (state.EnableNormalize == enabled)
            return;

        state.EnableNormalize = enabled;
        TriggerReload();
    }

    public void SetPseudoColor(string pseudoColor)
    {
        pseudoColor ??= string.Empty;
        if (string.Equals(state.PseudoColor, pseudoColor, StringComparison.Ordinal))
            return;

        state.PseudoColor = pseudoColor;
        TriggerReload();
    }

    public void SetAnalysisMode(AnalysisInteractionMode mode)
    {
        _analysisMode = mode;
        ClearAnalysisSelection();
    }

    public void SetPixelInspectorEnabled(bool enabled)
    {
        _pixelInspectorEnabled = enabled;
        if (!enabled)
        {
            CancelPixelInspectorRequest();
            _pendingPixelInspectorPoint = null;
            _pixelInspectorTimer.Stop();
            PixelInfoChanged?.Invoke(this, new ViewerPixelInfoEventArgs(string.Empty));
        }
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (_isInitialized)
            return;

        _isInitialized = true;
        int grayWidth = Math.Max(1, (int)Math.Round(CanvasRoot.ActualWidth > 0 ? CanvasRoot.ActualWidth : Viewport.ActualWidth));
        int grayHeight = Math.Max(1, (int)Math.Round(CanvasRoot.ActualHeight > 0 ? CanvasRoot.ActualHeight : Viewport.ActualHeight));
        var grayBitmap = new WriteableBitmap(grayWidth, grayHeight, 96, 96, PixelFormats.Gray8, null);
        byte[] grayPixels = new byte[grayWidth * grayHeight];
        Array.Fill(grayPixels, (byte)128);
        grayBitmap.WritePixels(new Int32Rect(0, 0, grayWidth, grayHeight), grayPixels, grayWidth, 0);
        BufferImage.Source = grayBitmap;

        EnsureViewSize();
        if (state.ViewWidth <= 0 || state.ViewHeight <= 0)
            return;

        RebuildBufferBitmap();
        ResetVisualOffsetToCenter();

        if (_imageId != Guid.Empty)
            _ = LoadImage(_imageId);
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        _lineProfileWindow?.Close();
        _roiStatisticsWindow?.Close();
        _histogramWindow?.Close();
    }

    private void OnSizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (!IsLoaded)
            return;

        int oldViewWidth = state.ViewWidth;
        int oldViewHeight = state.ViewHeight;

        EnsureViewSize();
        if (state.ViewWidth <= 0 || state.ViewHeight <= 0)
            return;

        if (oldViewWidth == state.ViewWidth && oldViewHeight == state.ViewHeight)
            return;

        RebuildBufferBitmap();
        ResetVisualOffsetToCenter();

        if (_imageId != Guid.Empty)
            TriggerReload();
    }

    private void EnsureViewSize()
    {
        int vw = Math.Max(1, (int)Math.Round(Viewport.ActualWidth));
        int vh = Math.Max(1, (int)Math.Round(Viewport.ActualHeight));

        state.ViewWidth = vw;
        state.ViewHeight = vh;
        state.BufferWidth = vw * 2;
        state.BufferHeight = vh * 2;
    }

    private void RebuildBufferBitmap()
    {
        if (state.BufferWidth <= 0 || state.BufferHeight <= 0)
            return;

        BufferImage.Source = new WriteableBitmap(
            state.BufferWidth,
            state.BufferHeight,
            96,
            96,
            PixelFormats.Gray8,
            null);
    }

    private void ResetVisualOffsetToCenter()
    {
        _offsetX = -state.ViewWidth / 2.0;
        _offsetY = -state.ViewHeight / 2.0;
        ResetPreviewScale();
        UpdateTransform();
    }

    private void Zoom(double factor)
    {
        state.Scale = Math.Clamp(state.Scale * factor, 0.1, 50);
        TriggerReload();
    }

    private void Rotate(int degrees)
    {
        state.Rotation = NormalizeRotation(state.Rotation + degrees);
        ResetVisualOffsetToCenter();
        TriggerReload();
    }

    private void OnMouseDown(object s, MouseButtonEventArgs e)
    {
        if (!_imageLoaded)
            return;

        if (e.ChangedButton != MouseButton.Left)
            return;

        Point pos = e.GetPosition(Viewport);

        if (_analysisMode != AnalysisInteractionMode.None)
        {
            _analysisStart = pos;
            _analysisEnd = pos;
            UpdateAnalysisOverlay();
            _ = UpdatePixelInspectorAsync(pos);
            return;
        }

        dragging = true;
        lastMouse = pos;
        Viewport.CaptureMouse();
        _ = UpdatePixelInspectorAsync(pos);
    }

    private async void OnMouseUp(object s, MouseButtonEventArgs e)
    {
        if (e.ChangedButton != MouseButton.Left)
            return;

        Point pos = e.GetPosition(Viewport);

        if (_analysisMode != AnalysisInteractionMode.None)
        {
            if (_analysisStart.HasValue && _analysisEnd.HasValue)
            {
                await ExecuteAnalysisAsync();
            }

            await UpdatePixelInspectorAsync(pos);
            return;
        }

        dragging = false;
        Viewport.ReleaseMouseCapture();
        await UpdatePixelInspectorAsync(pos);
    }

    private async void OnMouseMove(object s, MouseEventArgs e)
    {
        if (!_imageLoaded)
            return;

        Point pos = e.GetPosition(Viewport);

        if (_analysisMode != AnalysisInteractionMode.None)
        {
            if (_analysisStart.HasValue && e.LeftButton == MouseButtonState.Pressed)
            {
                _analysisEnd = pos;
                UpdateAnalysisOverlay();
            }

            await UpdatePixelInspectorAsync(pos);
            return;
        }

        if (dragging)
        {
            double dx = pos.X - lastMouse.X;
            double dy = pos.Y - lastMouse.Y;

            _offsetX += dx;
            _offsetY += dy;

            Pan(dx, dy);

            lastMouse = pos;
            UpdateTransform();
            CheckBufferEdge();
        }

        await UpdatePixelInspectorAsync(pos);
    }

    private void OnMouseWheel(object s, MouseWheelEventArgs e)
    {
        if (_imageId == Guid.Empty || !_imageLoaded)
            return;

        double factor = e.Delta > 0 ? 1.2 : 1.0 / 1.2;
        Point mouse = e.GetPosition(Viewport);
        ZoomAtPoint(mouse, factor);
    }

    private void Pan(double dx, double dy)
    {
        Vector imgDelta = ScreenDeltaToImageDelta(dx, dy);
        state.CenterX -= imgDelta.X;
        state.CenterY -= imgDelta.Y;
    }

    private void ZoomAtPoint(Point mousePos, double factor)
    {
        if (_imageId == Guid.Empty || !_imageLoaded)
            return;

        double oldScale = state.Scale;
        double newScale = Math.Clamp(oldScale * factor, 0.1, 20.0);
        if (Math.Abs(newScale - oldScale) < 1e-9)
            return;

        double screenDx = mousePos.X - state.ViewWidth / 2.0;
        double screenDy = mousePos.Y - state.ViewHeight / 2.0;

        Vector before = ScreenVectorToImageVector(screenDx, screenDy, oldScale);
        state.Scale = newScale;
        Vector after = ScreenVectorToImageVector(screenDx, screenDy, newScale);

        state.CenterX += before.X - after.X;
        state.CenterY += before.Y - after.Y;
        ApplyPreviewZoom(mousePos, factor);
        TriggerReload();
    }

    private void UpdateTransform()
    {
        // Apply a client-side preview scale immediately, then replace it with a fresh backend render.
        ImageScaleTransform.ScaleX = _previewScale;
        ImageScaleTransform.ScaleY = _previewScale;
        ImageScaleTransform.CenterX = _previewScaleCenter.X;
        ImageScaleTransform.CenterY = _previewScaleCenter.Y;
        ImageTransform.X = _offsetX;
        ImageTransform.Y = _offsetY;
    }

    private void TriggerReload()
    {
        if (_imageId == Guid.Empty)
            return;

        _reloadVersion++;
        // Newer interactions supersede any in-flight region request.
        CancelActiveRequest();
        QueueReload();
    }

    private void QueueReload()
    {
        _pendingReload = true;
        _requestTimer.Stop();
        _requestTimer.Start();
    }

    private void CancelActiveRequest()
    {
        if (!_isRequesting)
            return;

        try
        {
            _requestCts?.Cancel();
        }
        catch
        {
            // Ignore cancellation races during rapid zoom.
        }
    }

    private void ApplyPreviewZoom(Point mousePos, double factor)
    {
        _previewScale = Math.Clamp(_previewScale * factor, 0.25, 4.0);
        _previewScaleCenter = new Point(
            Math.Clamp(mousePos.X - _offsetX, 0, Math.Max(0, state.BufferWidth - 1)),
            Math.Clamp(mousePos.Y - _offsetY, 0, Math.Max(0, state.BufferHeight - 1)));
        UpdateTransform();
    }

    private void ResetPreviewScale()
    {
        _previewScale = 1.0;
        _previewScaleCenter = default;
    }

    private void CheckBufferEdge()
    {
        if (_imageId == Guid.Empty || state.BufferWidth <= 0 || state.BufferHeight <= 0)
            return;

        double left = -_offsetX;
        double top = -_offsetY;
        double right = left + state.ViewWidth;
        double bottom = top + state.ViewHeight;

        double marginX = state.BufferWidth * 0.25;
        double marginY = state.BufferHeight * 0.25;

        bool needReload =
            left < marginX ||
            top < marginY ||
            right > state.BufferWidth - marginX ||
            bottom > state.BufferHeight - marginY;

        if (!needReload)
            return;

        TriggerReload();
    }

    private async Task RequestBufferAsync()
    {
        if (_imageId == Guid.Empty || _isRequesting)
            return;

        EnsureViewSize();
        if (state.ViewWidth <= 0 || state.ViewHeight <= 0)
            return;

        using CancellationTokenSource cts = new();
        _requestCts = cts;
        _isRequesting = true;
        try
        {
            int requestVersion = _reloadVersion;
            _pendingReload = false;
            GetRegionRequest req = BuildRegionRequest();
            HttpResponseMessage res = await _http.PostAsJsonAsync($"{_backendBaseUrl}/api/imageView/GetImageRegion", req, cts.Token);
            if (!res.IsSuccessStatusCode)
                return;
            
            var resmsg = await res.Content.ReadFromJsonAsync<MessageResponse<byte[]>>(cancellationToken: cts.Token);
            if (resmsg?.Data is null)
                return;

            BitmapImage bmp = new();
            bmp.BeginInit();
            bmp.CacheOption = BitmapCacheOption.OnLoad;
            bmp.StreamSource = new MemoryStream(resmsg.Data);
            bmp.EndInit();
            bmp.Freeze();

            // Ignore stale responses that completed after a newer zoom/pan request.
            if (requestVersion != _reloadVersion)
                return;

            BufferImage.Source = bmp;
            ResetVisualOffsetToCenter();
            _imageLoaded = true;
        }
        catch (OperationCanceledException)
        {
            // A newer interaction superseded this request.
        }
        finally
        {
            if (ReferenceEquals(_requestCts, cts))
                _requestCts = null;
            _isRequesting = false;
            if (_pendingReload)
                QueueReload();
        }
    }

    private GetRegionRequest BuildRegionRequest()
    {
        bool swapWh = state.Rotation == 90 || state.Rotation == 270;
        int requestWidth = swapWh ? state.BufferHeight : state.BufferWidth;
        int requestHeight = swapWh ? state.BufferWidth : state.BufferHeight;

        return new GetRegionRequest
        {
            ImageId = _imageId,
            CenterX = (int)Math.Round(state.CenterX),
            CenterY = (int)Math.Round(state.CenterY),
            Width = requestWidth,
            Height = requestHeight,
            Scale = (float)state.Scale,
            Rotation = state.Rotation,
            FlipX = state.FlipX,
            FlipY = state.FlipY,
            EnableNormalize = state.EnableNormalize,
            Brightness = state.Brightness,
            Contrast = state.Contrast,
            PseudoColor = state.PseudoColor
        };
    }

    private Vector ScreenDeltaToImageDelta(double dx, double dy)
    {
        return ScreenVectorToImageVector(dx, dy, state.Scale);
    }

    private Vector ScreenVectorToImageVector(double screenDx, double screenDy, double scale)
    {
        double x = screenDx / scale;
        double y = screenDy / scale;

        if (state.FlipX)
            x = -x;
        if (state.FlipY)
            y = -y;

        return NormalizeRotation(state.Rotation) switch
        {
            90 => new Vector(y, -x),
            180 => new Vector(-x, -y),
            270 => new Vector(-y, x),
            _ => new Vector(x, y)
        };
    }

    private static int NormalizeRotation(int rotation)
    {
        rotation %= 360;
        if (rotation < 0)
            rotation += 360;

        if (rotation == 0 || rotation == 90 || rotation == 180 || rotation == 270)
            return rotation;

        int q = (int)Math.Round(rotation / 90.0);
        q %= 4;
        if (q < 0)
            q += 4;
        return q * 90;
    }

    private async Task UpdatePixelInspectorAsync(Point viewportPoint)
    {
        if (!_pixelInspectorEnabled || !_imageLoaded)
            return;

        _pendingPixelInspectorPoint = viewportPoint;
        _pixelInspectorTimer.Stop();
        _pixelInspectorTimer.Start();
    }

    private async Task ProcessPendingPixelInspectorAsync()
    {
        if (!_pixelInspectorEnabled || !_imageLoaded || !_pendingPixelInspectorPoint.HasValue)
            return;

        Point viewportPoint = _pendingPixelInspectorPoint.Value;
        _pendingPixelInspectorPoint = null;
        CancelPixelInspectorRequest();
        using CancellationTokenSource cts = new();
        _pixelInspectorCts = cts;
        // InspectPixel asks the backend for the raw/display value of a single pixel under the cursor.
        Point renderPoint = ViewportToRenderPoint(viewportPoint);
        try
        {
            PixelInspectorResult? result = await InspectPixelAsync((int)Math.Round(renderPoint.X), (int)Math.Round(renderPoint.Y), cts.Token);
            if (result is null)
                return;

            PixelInfoChanged?.Invoke(this,
                new ViewerPixelInfoEventArgs($"Pixel ({result.X}, {result.Y}) Raw {result.RawText} Display {result.DisplayText}"));
        }
        catch (OperationCanceledException)
        {
            // A newer mouse position superseded this sample.
        }
        finally
        {
            if (ReferenceEquals(_pixelInspectorCts, cts))
                _pixelInspectorCts = null;
        }
    }

    private Point ViewportToRenderPoint(Point viewportPoint)
    {
        return new Point(viewportPoint.X - _offsetX, viewportPoint.Y - _offsetY);
    }

    private void CancelPixelInspectorRequest()
    {
        try
        {
            _pixelInspectorCts?.Cancel();
        }
        catch
        {
            // Ignore cancellation races during rapid pointer movement.
        }
    }

    private async Task<PixelInspectorResult?> InspectPixelAsync(int renderX, int renderY, CancellationToken cancellationToken)
    {
        var req = new PixelInspectRequest
        {
            Region = BuildRegionRequest(),
            X = Math.Clamp(renderX, 0, Math.Max(0, state.BufferWidth - 1)),
            Y = Math.Clamp(renderY, 0, Math.Max(0, state.BufferHeight - 1))
        };
        HttpResponseMessage response = await _http.PostAsJsonAsync($"{_backendBaseUrl}/api/image/InspectPixel", req, cancellationToken);
        if (!response.IsSuccessStatusCode)
            return default;

        return await response.Content.ReadFromJsonAsync<PixelInspectorResult>(cancellationToken: cancellationToken);
    }

    private async Task<LineProfileResult?> GetLineProfileAsync(Point p0, Point p1)
    {
        var req = new LineProfileRequest
        {
            Region = BuildRegionRequest(),
            X0 = Math.Clamp((int)Math.Round(p0.X), 0, Math.Max(0, state.BufferWidth - 1)),
            Y0 = Math.Clamp((int)Math.Round(p0.Y), 0, Math.Max(0, state.BufferHeight - 1)),
            X1 = Math.Clamp((int)Math.Round(p1.X), 0, Math.Max(0, state.BufferWidth - 1)),
            Y1 = Math.Clamp((int)Math.Round(p1.Y), 0, Math.Max(0, state.BufferHeight - 1))
        };
        return await PostAnalysisAsync<LineProfileRequest, LineProfileResult>("GetLineProfile", req);
    }

    private async Task<RoiStatisticsResult?> GetRoiStatisticsAsync(Point p0, Point p1)
    {
        RoiRequest req = BuildRoiRequest(p0, p1);
        return await PostAnalysisAsync<RoiRequest, RoiStatisticsResult>("GetRoiStatistics", req);
    }

    private async Task<HistogramResult?> GetHistogramAsync(Point p0, Point p1)
    {
        RoiRequest req = BuildRoiRequest(p0, p1);
        return await PostAnalysisAsync<RoiRequest, HistogramResult>("GetHistogram", req);
    }

    private RoiRequest BuildRoiRequest(Point p0, Point p1)
    {
        return new RoiRequest
        {
            Region = BuildRegionRequest(),
            X0 = Math.Clamp((int)Math.Round(p0.X), 0, Math.Max(0, state.BufferWidth - 1)),
            Y0 = Math.Clamp((int)Math.Round(p0.Y), 0, Math.Max(0, state.BufferHeight - 1)),
            X1 = Math.Clamp((int)Math.Round(p1.X), 0, Math.Max(0, state.BufferWidth - 1)),
            Y1 = Math.Clamp((int)Math.Round(p1.Y), 0, Math.Max(0, state.BufferHeight - 1))
        };
    }

    private async Task<TResponse?> PostAnalysisAsync<TRequest, TResponse>(string action, TRequest request)
    {
        if (_imageId == Guid.Empty || !_imageLoaded)
            return default;

        EnsureViewSize();
        try
        {
            HttpResponseMessage response = await _http.PostAsJsonAsync($"{_backendBaseUrl}/api/image/{action}", request);
            if (!response.IsSuccessStatusCode)
                return default;

            return await response.Content.ReadFromJsonAsync<TResponse>();
        }
        catch
        {
            return default;
        }
    }

    private void UpdateAnalysisOverlay()
    {
        if (_analysisMode == AnalysisInteractionMode.LineProfile && _analysisStart.HasValue && _analysisEnd.HasValue)
        {
            Point p0 = _analysisStart.Value;
            Point p1 = _analysisEnd.Value;
            LineProfileOverlay.X1 = p0.X;
            LineProfileOverlay.Y1 = p0.Y;
            LineProfileOverlay.X2 = p1.X;
            LineProfileOverlay.Y2 = p1.Y;
            LineProfileOverlay.Visibility = Visibility.Visible;
            RoiOverlay.Visibility = Visibility.Collapsed;
            return;
        }

        if ((_analysisMode == AnalysisInteractionMode.RoiStatistics || _analysisMode == AnalysisInteractionMode.Histogram) &&
            _analysisStart.HasValue && _analysisEnd.HasValue)
        {
            Point p0 = _analysisStart.Value;
            Point p1 = _analysisEnd.Value;
            double left = Math.Min(p0.X, p1.X);
            double top = Math.Min(p0.Y, p1.Y);
            double width = Math.Max(1, Math.Abs(p1.X - p0.X));
            double height = Math.Max(1, Math.Abs(p1.Y - p0.Y));

            Canvas.SetLeft(RoiOverlay, left);
            Canvas.SetTop(RoiOverlay, top);
            RoiOverlay.Width = width;
            RoiOverlay.Height = height;
            RoiOverlay.Visibility = Visibility.Visible;
            LineProfileOverlay.Visibility = Visibility.Collapsed;
            return;
        }

        LineProfileOverlay.Visibility = Visibility.Collapsed;
        RoiOverlay.Visibility = Visibility.Collapsed;
    }

    private async Task ExecuteAnalysisAsync()
    {
        if (!_analysisStart.HasValue || !_analysisEnd.HasValue)
            return;

        Point renderP0 = ViewportToRenderPoint(_analysisStart.Value);
        Point renderP1 = ViewportToRenderPoint(_analysisEnd.Value);

        switch (_analysisMode)
        {
            case AnalysisInteractionMode.LineProfile:
            {
                LineProfileResult? profile = await GetLineProfileAsync(renderP0, renderP1);
                if (profile is null)
                    return;

                _lineProfileWindow ??= new LineProfileWindow();
                _lineProfileWindow.Closed -= LineProfileWindowOnClosed;
                _lineProfileWindow.Closed += LineProfileWindowOnClosed;
                _lineProfileWindow.Owner = Window.GetWindow(this);
                _lineProfileWindow.Show();
                _lineProfileWindow.Activate();
                _lineProfileWindow.UpdateProfile(profile);
                break;
            }
            case AnalysisInteractionMode.RoiStatistics:
            {
                RoiStatisticsResult? stats = await GetRoiStatisticsAsync(renderP0, renderP1);
                if (stats is null)
                    return;

                _roiStatisticsWindow ??= new RoiStatisticsWindow();
                _roiStatisticsWindow.Closed -= RoiStatisticsWindowOnClosed;
                _roiStatisticsWindow.Closed += RoiStatisticsWindowOnClosed;
                _roiStatisticsWindow.Owner = Window.GetWindow(this);
                _roiStatisticsWindow.Show();
                _roiStatisticsWindow.Activate();
                _roiStatisticsWindow.UpdateStatistics(stats);
                break;
            }
            case AnalysisInteractionMode.Histogram:
            {
                HistogramResult? histogram = await GetHistogramAsync(renderP0, renderP1);
                if (histogram is null)
                    return;

                _histogramWindow ??= new HistogramWindow();
                _histogramWindow.Closed -= HistogramWindowOnClosed;
                _histogramWindow.Closed += HistogramWindowOnClosed;
                _histogramWindow.Owner = Window.GetWindow(this);
                _histogramWindow.Show();
                _histogramWindow.Activate();
                _histogramWindow.UpdateHistogram(histogram);
                break;
            }
        }
    }

    private void ClearAnalysisSelection()
    {
        _analysisStart = null;
        _analysisEnd = null;
        UpdateAnalysisOverlay();
    }

    private void LineProfileWindowOnClosed(object? sender, EventArgs e)
    {
        _lineProfileWindow = null;
    }

    private void RoiStatisticsWindowOnClosed(object? sender, EventArgs e)
    {
        _roiStatisticsWindow = null;
    }

    private void HistogramWindowOnClosed(object? sender, EventArgs e)
    {
        _histogramWindow = null;
    }
}

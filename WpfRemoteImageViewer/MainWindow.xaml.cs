using System.IO;
using System.Net.Http;
using System.Text;
using System.Windows;
using Microsoft.Win32;
using Newtonsoft.Json;

namespace WpfRemoteImageViewer;

public partial class MainWindow : Window
{
    private const string DefaultTestImageDirectory = "F:/照片";
    private readonly string _backendBaseUrl = ViewerClientSettings.Current.BackendBaseUrl;

    private AnalysisInteractionMode _analysisMode = AnalysisInteractionMode.None;
    private bool _pixelInspectorEnabled = true;

    public MainWindow()
    {
        InitializeComponent();
        Viewer.PixelInfoChanged += ViewerOnPixelInfoChanged;
    }

    private void Window_Loaded(object sender, RoutedEventArgs e)
    {
        cmbLightMode.ItemsSource = Enum.GetValues(typeof(global::LightRoadType));
        cmbLightMode.SelectedItem = global::LightRoadType.RL;
        cmbPseudoColor.SelectedIndex = 0;
        cmbPseudoColor.IsEnabled = false;
        UpdateAnalysisMenuHeaders();
        Viewer.SetPixelInspectorEnabled(_pixelInspectorEnabled);
        txtStatus.Text = "“打开图片”通过 ReportID/IAID/SwathID 等参数调用 OpenImage；本地图片从 文件 菜单打开。";
    }

    private async void MenuOpenLocalTestImage_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            (string filePath, ImageInfo imageInfo)? localImage = SelectLocalImage(
                title: "选择本地测试图像文件",
                initialDirectory: DefaultTestImageDirectory);
            if (!localImage.HasValue)
                return;

            await LoadImageFromBackendAsync(localImage.Value.filePath, localImage.Value.imageInfo, "已打开本地测试图片");
        }
        catch (Exception ex)
        {
            txtStatus.Text = $"打开本地测试图片失败: {ex.Message}";
        }
    }

    private async void MenuOpenLocalImage_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            (string filePath, ImageInfo imageInfo)? localImage = SelectLocalImage(
                title: "选择本地图片",
                initialDirectory: null);
            if (!localImage.HasValue)
                return;

            await LoadImageFromBackendAsync(localImage.Value.filePath, localImage.Value.imageInfo, "已直接打开本地图片");
        }
        catch (Exception ex)
        {
            txtStatus.Text = $"直接打开本地图片失败: {ex.Message}";
        }
    }

    private async void BtnOpenImage_Click(object sender, RoutedEventArgs e)
    {
        btnOpenImage.IsEnabled = false;

        try
        {
            if (!TryBuildOpenImageRequest(out global::OpenImageRequest? request, out string? errorMessage))
            {
                txtStatus.Text = errorMessage ?? "参数无效";
                return;
            }

            OpenImageCallResult openResult = await CallOpenImageAsync(request!);
            if (!openResult.Success)
            {
                txtStatus.Text = openResult.Message;
                return;
            }

            Guid imageId = openResult.Response?.Data?.ImageID ?? Guid.Empty;
            if (imageId == Guid.Empty)
            {
                txtStatus.Text = "OpenImage 调用成功，但后端未返回可用 ImageID。";
                return;
            }

            await Viewer.LoadImage(imageId);
            txtStatus.Text = $"OpenImage 调用成功，ImageID={imageId}";
            ResetViewerControls();
        }
        catch (Exception ex)
        {
            txtStatus.Text = $"打开失败: {ex.Message}";
        }
        finally
        {
            btnOpenImage.IsEnabled = true;
        }
    }

    private async Task<OpenImageCallResult> CallOpenImageAsync(global::OpenImageRequest request)
    {
        using HttpClient client = new();

        StringContent content = new(
            JsonConvert.SerializeObject(request),
            Encoding.UTF8,
            "application/json");

        HttpResponseMessage response = await client.PostAsync($"{_backendBaseUrl}/api/imageView/OpenImage", content);
        if (!response.IsSuccessStatusCode)
        {
            string errorText = await response.Content.ReadAsStringAsync();
            return new OpenImageCallResult(false, $"OpenImage 调用失败: {(int)response.StatusCode} {response.StatusCode} {errorText}", null);
        }

        string jsonStr = await response.Content.ReadAsStringAsync();
        global::MessageResponse<Common.OpenImageResponse>? messageResponse =
            JsonConvert.DeserializeObject<global::MessageResponse<Common.OpenImageResponse>>(jsonStr);

        if (messageResponse == null)
            return new OpenImageCallResult(false, "OpenImage 返回内容为空", null);

        if (messageResponse.ErrorCode != 0)
            return new OpenImageCallResult(false, $"OpenImage 返回错误: {messageResponse.ErrorMessage}", messageResponse);

        return new OpenImageCallResult(true, "OpenImage 调用成功", messageResponse);
    }

    private (string filePath, ImageInfo imageInfo)? SelectLocalImage(string title, string? initialDirectory)
    {
        OpenFileDialog openFileDialog = new()
        {
            Title = title,
            Filter = "RAW 文件 (*.raw)|*.raw|所有文件 (*.*)|*.*"
        };

        if (!string.IsNullOrWhiteSpace(initialDirectory) && Directory.Exists(initialDirectory))
            openFileDialog.InitialDirectory = initialDirectory;

        if (openFileDialog.ShowDialog() != true)
            return null;

        string filePath = openFileDialog.FileName;
        string fileName = Path.GetFileNameWithoutExtension(filePath);
        string fileDir = Path.GetDirectoryName(filePath) ?? string.Empty;
        string jsonPath = Path.Combine(fileDir, fileName + ".json");

        if (!File.Exists(jsonPath))
            throw new FileNotFoundException($"未找到配置文件: {fileName}.json", jsonPath);

        string jsonContent = File.ReadAllText(jsonPath);
        ImageInfo? imageInfo = JsonConvert.DeserializeObject<ImageInfo>(jsonContent);
        if (imageInfo == null)
            throw new InvalidOperationException("JSON 文件解析失败");

        return (filePath, imageInfo);
    }

    private async Task LoadImageFromBackendAsync(string filePath, ImageInfo imageInfo, string statusPrefix)
    {
        using HttpClient client = new();

        var request = new { filePath, imageInfo };
        StringContent content = new(
            JsonConvert.SerializeObject(request),
            Encoding.UTF8,
            "application/json");

        HttpResponseMessage response = await client.PostAsync($"{_backendBaseUrl}/api/imageView/LoadFromFile", content);
        if (!response.IsSuccessStatusCode)
        {
            string errorText = await response.Content.ReadAsStringAsync();
            txtStatus.Text = $"{statusPrefix}，但 LoadFromFile 失败: {(int)response.StatusCode} {response.StatusCode} {errorText}";
            return;
        }

        string jsonStr = await response.Content.ReadAsStringAsync();
        LoadImageResponse? loadResponse = JsonConvert.DeserializeObject<LoadImageResponse>(jsonStr);
        if (loadResponse == null)
        {
            txtStatus.Text = $"{statusPrefix}，但 LoadFromFile 返回为空";
            return;
        }

        await Viewer.LoadImage(loadResponse.ImageId);
        txtStatus.Text = $"{statusPrefix}: {Path.GetFileName(filePath)} ({loadResponse.ImageWidth}x{loadResponse.ImageHeight})";
        ResetViewerControls();
    }

    private bool TryBuildOpenImageRequest(out global::OpenImageRequest? request, out string? errorMessage)
    {
        request = null;
        errorMessage = null;

        if (!Guid.TryParse(txtReportId.Text.Trim(), out Guid reportId))
        {
            errorMessage = "ReportID 不是有效的 Guid";
            return false;
        }

        if (!int.TryParse(txtIaId.Text.Trim(), out int iaId))
        {
            errorMessage = "IAID 不是有效整数";
            return false;
        }

        if (!int.TryParse(txtSwathId.Text.Trim(), out int swathId))
        {
            errorMessage = "SwathID 不是有效整数";
            return false;
        }

        if (!int.TryParse(txtStartX.Text.Trim(), out int startX))
        {
            errorMessage = "StartX 不是有效整数";
            return false;
        }

        if (!int.TryParse(txtEndX.Text.Trim(), out int endX))
        {
            errorMessage = "EndX 不是有效整数";
            return false;
        }

        if (cmbLightMode.SelectedItem is not global::LightRoadType lightMode)
        {
            errorMessage = "LightMode 未选择";
            return false;
        }

        request = new global::OpenImageRequest
        {
            ReportID = reportId,
            IAID = iaId,
            SwathID = swathId,
            StartX = startX,
            EndX = endX,
            LightMode = lightMode
        };

        return true;
    }

    private void ResetViewerControls()
    {
        sliderBrightness.Value = 0;
        sliderContrast.Value = 0;
        chkFlipX.IsChecked = false;
        chkFlipY.IsChecked = false;
        chkNormalize.IsChecked = false;
        chkPseudoColor.IsChecked = false;
        cmbPseudoColor.SelectedIndex = 0;
        cmbPseudoColor.IsEnabled = false;
        Viewer.SetNormalize(false);
        Viewer.SetPseudoColor(string.Empty);

        _analysisMode = AnalysisInteractionMode.None;
        _pixelInspectorEnabled = true;
        Viewer.SetAnalysisMode(_analysisMode);
        Viewer.SetPixelInspectorEnabled(_pixelInspectorEnabled);
        UpdateAnalysisMenuHeaders();
    }

    private void BtnZoomIn_Click(object sender, RoutedEventArgs e)
    {
        Viewer.ZoomIn();
    }

    private void BtnZoomOut_Click(object sender, RoutedEventArgs e)
    {
        Viewer.ZoomOut();
    }

    private void BtnReset_Click(object sender, RoutedEventArgs e)
    {
        Viewer.ResetView();
        ResetViewerControls();
    }

    private void BtnRotateLeft_Click(object sender, RoutedEventArgs e)
    {
        Viewer.RotateCounterClockwise90();
    }

    private void BtnRotateRight_Click(object sender, RoutedEventArgs e)
    {
        Viewer.RotateClockwise90();
    }

    private void ChkFlipX_Changed(object sender, RoutedEventArgs e)
    {
        bool flipX = chkFlipX.IsChecked == true;
        bool flipY = chkFlipY.IsChecked == true;
        Viewer.SetFlip(flipX, flipY);
    }

    private void ChkFlipY_Changed(object sender, RoutedEventArgs e)
    {
        bool flipX = chkFlipX.IsChecked == true;
        bool flipY = chkFlipY.IsChecked == true;
        Viewer.SetFlip(flipX, flipY);
    }

    private void SliderBrightness_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        Viewer.SetBrightness(sliderBrightness.Value);
        txtBrightness.Text = sliderBrightness.Value.ToString("F0");
    }

    private void SliderContrast_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        Viewer.SetContrast(sliderContrast.Value);
        txtContrast.Text = sliderContrast.Value.ToString("F0");
    }

    private void ChkNormalize_Changed(object sender, RoutedEventArgs e)
    {
        Viewer.SetNormalize(chkNormalize.IsChecked == true);
    }

    private void ChkPseudoColor_Changed(object sender, RoutedEventArgs e)
    {
        bool enabled = chkPseudoColor.IsChecked == true;
        cmbPseudoColor.IsEnabled = enabled;
        Viewer.SetPseudoColor(enabled ? GetSelectedPseudoColor() : string.Empty);
    }

    private void CmbPseudoColor_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        if (chkPseudoColor.IsChecked == true)
        {
            Viewer.SetPseudoColor(GetSelectedPseudoColor());
        }
    }

    private string GetSelectedPseudoColor()
    {
        return cmbPseudoColor.SelectedItem switch
        {
            System.Windows.Controls.ComboBoxItem item when item.Content is string value => value,
            _ => "Jet"
        };
    }

    private void MenuLineProfile_Click(object sender, RoutedEventArgs e)
    {
        ToggleAnalysisMode(AnalysisInteractionMode.LineProfile);
    }

    private void MenuRoiStatistics_Click(object sender, RoutedEventArgs e)
    {
        ToggleAnalysisMode(AnalysisInteractionMode.RoiStatistics);
    }

    private void MenuHistogram_Click(object sender, RoutedEventArgs e)
    {
        ToggleAnalysisMode(AnalysisInteractionMode.Histogram);
    }

    private void MenuPixelInspector_Click(object sender, RoutedEventArgs e)
    {
        _pixelInspectorEnabled = !_pixelInspectorEnabled;
        Viewer.SetPixelInspectorEnabled(_pixelInspectorEnabled);
        UpdateAnalysisMenuHeaders();
    }

    private void ToggleAnalysisMode(AnalysisInteractionMode mode)
    {
        _analysisMode = _analysisMode == mode ? AnalysisInteractionMode.None : mode;
        Viewer.SetAnalysisMode(_analysisMode);
        UpdateAnalysisMenuHeaders();
    }

    private void UpdateAnalysisMenuHeaders()
    {
        menuLineProfile.Header = GetCheckedMenuHeader("Line Profile", _analysisMode == AnalysisInteractionMode.LineProfile);
        menuRoiStatistics.Header = GetCheckedMenuHeader("ROI Statistics", _analysisMode == AnalysisInteractionMode.RoiStatistics);
        menuHistogram.Header = GetCheckedMenuHeader("Histogram", _analysisMode == AnalysisInteractionMode.Histogram);
        menuPixelInspector.Header = GetCheckedMenuHeader("Pixel Inspector", _pixelInspectorEnabled);
    }

    private static string GetCheckedMenuHeader(string title, bool enabled)
    {
        return enabled ? $"[x] {title}" : $"[ ] {title}";
    }

    private void ViewerOnPixelInfoChanged(object? sender, ViewerPixelInfoEventArgs e)
    {
        if (!string.IsNullOrWhiteSpace(e.Text))
        {
            txtStatus.Text = e.Text;
        }
    }

    private sealed record OpenImageCallResult(
        bool Success,
        string Message,
        global::MessageResponse<Common.OpenImageResponse>? Response);
}

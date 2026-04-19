using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Navigation;
using System.Windows.Shapes;
using Microsoft.Win32;
using Newtonsoft.Json;

namespace WpfMemoryImageViewer
{
    /// <summary>
    /// Interaction logic for MainWindow.xaml
    /// </summary>
    public unsafe partial class MainWindow : Window
    {
        private BigImageViewerManager _viewerManager;
        private Point _lastMousePos;

        public MainWindow()
        {
            InitializeComponent();

            // 初始化Image控件为透明占位图
            InitializeImageWithPlaceholder();
        }

        private void InitializeImageWithPlaceholder()
        {
            // 创建一个透明的占位图（1024x768）
            WriteableBitmap placeholder = new WriteableBitmap(1024, 768, 96, 96, PixelFormats.Gray8, null);
            imgViewer.Source = placeholder;
        }

        private void Window_Loaded(object sender, RoutedEventArgs e)
        {
            // 获取Image的TranslateTransform并初始化查看器管理
            if (imgViewer.RenderTransform is TranslateTransform tt)
            {
                _viewerManager = new BigImageViewerManager(imgViewer, tt);
                _viewerManager.StatusChanged += (_, status) =>
                {
                    Dispatcher.Invoke(() => txtStatus.Text = status);
                };
            }
            txtStatus.Text = "请从 文件->打开 菜单中打开图像文件";
        }

        private void* LoadHugeImage()
        {
            var info = BigMemory.ReadFromFile("F:/照片/8bit2.raw");
            return info.Point.ToPointer();
        }

        #region 鼠标操作

        private void Image_MouseDown(object sender, MouseButtonEventArgs e)
        {
            _lastMousePos = e.GetPosition(imgViewer);
        }

        private void Image_MouseMove(object sender, MouseEventArgs e)
        {
            if (e.LeftButton != MouseButtonState.Pressed)
                return;

            Point currentPos = e.GetPosition(imgViewer);
            int dx = (int)(currentPos.X - _lastMousePos.X);
            int dy = (int)(currentPos.Y - _lastMousePos.Y);

            _viewerManager.Pan(dx, dy);

            _lastMousePos = currentPos;
        }

        private void Image_MouseWheel(object sender, MouseWheelEventArgs e)
        {
            double factor = e.Delta > 0 ? 1.2 : 1.0 / 1.2;
            _viewerManager.Zoom(factor);
        }

        #endregion

        #region 菜单事件

        private void MenuFileOpen_Click(object sender, RoutedEventArgs e)
        {
            OpenFileDialog openFileDialog = new OpenFileDialog
            {
                Title = "打开图像文件",
                Filter = "RAW 文件 (*.raw)|*.raw|所有文件 (*.*)|*.*",
                InitialDirectory = "F:/照片"
            };

            if (openFileDialog.ShowDialog() == true)
            {
                try
                {
                    string filePath = openFileDialog.FileName;
                    string fileName = System.IO.Path.GetFileNameWithoutExtension(filePath);
                    string fileDir = System.IO.Path.GetDirectoryName(filePath);
                    string jsonPath = System.IO.Path.Combine(fileDir, fileName + ".json");

                    ImageInfo imageInfo = null;

                    // 查找并读取JSON文件
                    if (File.Exists(jsonPath))
                    {
                        try
                        {
                            string jsonContent = File.ReadAllText(jsonPath);
                            imageInfo = JsonConvert.DeserializeObject<ImageInfo>(jsonContent);
                            txtStatus.Text = "JSON文件已加载";
                        }
                        catch (Exception ex)
                        {
                            txtStatus.Text = $"JSON文件解析失败: {ex.Message}";
                            imageInfo = null;
                        }
                    }
                    else
                    {
                        txtStatus.Text = $"未找到配置文件: {fileName}.json";
                    }

                    // 如果没有JSON文件或解析失败，提示用户
                    if (imageInfo == null)
                    {
                        txtStatus.Text += " - 请提供有效的JSON配置文件";
                        return;
                    }

                    // 从文件加载图像
                    var info = BigMemory.ReadFromFile(filePath);
                    if (info == null)
                    {
                        txtStatus.Text = "RAW文件加载失败";
                        return;
                    }

                    // 使用JSON中的图像信息加载
                    _viewerManager.LoadImage(info.Point.ToPointer(), imageInfo.imageWidth, imageInfo.imageHeight);
                    txtStatus.Text = $"图像已加载: {System.IO.Path.GetFileName(filePath)} ({imageInfo.imageWidth}x{imageInfo.imageHeight})";
                    
                    // 重置视图控制
                    chkFlipX.IsChecked = false;
                    chkFlipY.IsChecked = false;
                    sliderBrightness.Value = 0;
                    sliderContrast.Value = 0;
                }
                catch (Exception ex)
                {
                    txtStatus.Text = $"打开失败: {ex.Message}";
                }
            }
        }

        #endregion

        #region 工具栏按钮

        private void BtnZoomIn_Click(object sender, RoutedEventArgs e)
        {
            _viewerManager.Zoom(1.2);
        }

        private void BtnZoomOut_Click(object sender, RoutedEventArgs e)
        {
            _viewerManager.Zoom(1.0 / 1.2);
        }

        private void BtnReset_Click(object sender, RoutedEventArgs e)
        {
            _viewerManager.Reset();
            chkFlipX.IsChecked = false;
            chkFlipY.IsChecked = false;
            txtStatus.Text = "已重置视图";
        }

        private void BtnRotateLeft_Click(object sender, RoutedEventArgs e)
        {
            _viewerManager.Rotate(-90);
        }

        private void BtnRotateRight_Click(object sender, RoutedEventArgs e)
        {
            _viewerManager.Rotate(90);
        }

        private void ChkFlipX_Changed(object sender, RoutedEventArgs e)
        {
            bool flipX = chkFlipX.IsChecked ?? false;
            bool flipY = chkFlipY.IsChecked ?? false;
            _viewerManager.SetFlip(flipX, flipY);
        }

        private void ChkFlipY_Changed(object sender, RoutedEventArgs e)
        {
            bool flipX = chkFlipX.IsChecked ?? false;
            bool flipY = chkFlipY.IsChecked ?? false;
            _viewerManager.SetFlip(flipX, flipY);
        }

        private void SliderBrightness_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (_viewerManager == null) return;
            _viewerManager.SetBrightness(sliderBrightness.Value);
            txtBrightness.Text = sliderBrightness.Value.ToString("F0");
        }

        private void SliderContrast_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (_viewerManager == null) return;
            _viewerManager.SetContrast(sliderContrast.Value);
            txtContrast.Text = sliderContrast.Value.ToString("F0");
        }

        #endregion
    }
}
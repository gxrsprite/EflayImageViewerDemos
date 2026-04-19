using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Ruifei.ImageDtoOps;

namespace WpfMemoryImageViewer
{
    /// <summary>
    /// 本地内存大图查看器，基于 ViewState 管理状态
    /// </summary>
    public unsafe class BigImageViewerManager
    {
        private readonly ViewerState _state;
        private readonly Image _imageControl;
        private readonly TranslateTransform? _imageTransform;
        private readonly DispatcherTimer _updateTimer;

        private void* _imagePtr;
        private int _imageWidth;
        private int _imageHeight;
        private int _pixelSize = 1;
        
        private double _offsetX = 0;
        private double _offsetY = 0;

        public event EventHandler<string>? StatusChanged;

        public BigImageViewerManager(Image imageControl, TranslateTransform? imageTransform = null)
        {
            _state = new ViewerState();
            _imageControl = imageControl;
            _imageTransform = imageTransform;

            // 防止过快更新
            _updateTimer = new DispatcherTimer
            {
                Interval = TimeSpan.FromMilliseconds(100)
            };
            _updateTimer.Tick += (_, __) =>
            {
                _updateTimer.Stop();
                UpdateView();
            };
        }

        /// <summary>
        /// 初始化图像加载（本地内存指针）
        /// </summary>
        public void LoadImage(void* imagePtr, int imageWidth, int imageHeight)
        {
            _imagePtr = imagePtr;
            _imageWidth = imageWidth;
            _imageHeight = imageHeight;

            EnsureViewSize();

            _state.Scale = 1.0f;
            _state.CenterX = imageWidth / 2;
            _state.CenterY = imageHeight / 2;
            _state.Rotation = 0;
            _state.FlipX = false;
            _state.FlipY = false;
            _state.ImageWidth = imageWidth;
            _state.ImageHeight = imageHeight;
            
            _offsetX = 0;
            _offsetY = 0;

            UpdateView();
        }

        /// <summary>
        /// 缩放
        /// </summary>
        public void Zoom(double factor)
        {
            _state.Scale *= (float)factor;
            _state.Scale = Math.Clamp(_state.Scale, 0.1f, 50f);
            ScheduleUpdate();
            UpdateStatus();
        }

        /// <summary>
        /// 平移
        /// </summary>
        public void Pan(int dx, int dy)
        {
            _offsetX += dx;
            _offsetY += dy;
            UpdateTransform();
        }

        /// <summary>
        /// 重置视图
        /// </summary>
        public void Reset()
        {
            _state.Scale = 1.0f;
            _state.CenterX = _imageWidth / 2;
            _state.CenterY = _imageHeight / 2;
            _state.Rotation = 0;
            _state.FlipX = false;
            _state.FlipY = false;
            _offsetX = 0;
            _offsetY = 0;
            ScheduleUpdate();
            UpdateStatus();
        }

        /// <summary>
        /// 旋转
        /// </summary>
        public void Rotate(int degrees)
        {
            _state.Rotation = (_state.Rotation + degrees) % 360;
            if (_state.Rotation < 0)
                _state.Rotation += 360;

            ScheduleUpdate();
            UpdateStatus();
        }

        /// <summary>
        /// 设置翻转
        /// </summary>
        public void SetFlip(bool flipX, bool flipY)
        {
            _state.FlipX = flipX;
            _state.FlipY = flipY;
            ScheduleUpdate();
        }

        /// <summary>
        /// 设置亮度
        /// </summary>
        public void SetBrightness(double brightness)
        {
            _state.Brightness = brightness;
            ScheduleUpdate();
        }

        /// <summary>
        /// 设置对比度
        /// </summary>
        public void SetContrast(double contrast)
        {
            _state.Contrast = contrast;
            ScheduleUpdate();
        }

        public ViewerState GetState() => _state;

        private void EnsureViewSize()
        {
            _state.ViewWidth = (int)_imageControl.ActualWidth;
            _state.ViewHeight = (int)_imageControl.ActualHeight;

            if (_state.ViewWidth <= 0 || _state.ViewHeight <= 0)
            {
                _state.ViewWidth = 1024;
                _state.ViewHeight = 768;
            }

            _state.BufferWidth = _state.ViewWidth;
            _state.BufferHeight = _state.ViewHeight;
        }

        private void ScheduleUpdate()
        {
            _updateTimer.Stop();
            _updateTimer.Start();
        }

        private void UpdateView()
        {
            if (_imagePtr == null)
                return;

            try
            {
                EnsureViewSize();

                // 计算要从原图中裁剪的区域
                int cropWidth = (int)(_state.ViewWidth / _state.Scale);
                int cropHeight = (int)(_state.ViewHeight / _state.Scale);

                if (cropWidth < 1) cropWidth = 1;
                if (cropHeight < 1) cropHeight = 1;

                // 1. 裁剪
                void* croppedPtr = Cropper.CropRegionWithPadding(
                    _imagePtr,
                    _imageWidth,
                    _imageHeight,
                    _state.CenterX,
                    _state.CenterY,
                    cropWidth,
                    cropHeight,
                    _pixelSize,
                    0);

                byte* outputPtr = (byte*)croppedPtr;

                // 2. 如果需要缩放到显示大小
                if (_state.Scale != 1.0f)
                {
                    int outSize = _state.ViewWidth * _state.ViewHeight;
                    byte* scaledPtr = (byte*)Marshal.AllocHGlobal(outSize);

                    ImageHelper.ScaleBilinear(
                        (byte*)croppedPtr,
                        cropWidth,
                        cropHeight,
                        scaledPtr,
                        _state.ViewWidth,
                        _state.ViewHeight);

                    Marshal.FreeHGlobal((IntPtr)croppedPtr);
                    outputPtr = scaledPtr;
                }

                // 3. 应用亮度/对比度调整
                if (Math.Abs(_state.Brightness) > 0.01 || Math.Abs(_state.Contrast) > 0.01)
                {
                    // 创建临时 ImageDataDto 用于亮度对比度调整
                    var tempDto = new ImageDataDto
                    {
                        Image = new IntPtr(outputPtr),
                        ImageWidth = _state.ViewWidth,
                        ImageHeight = _state.ViewHeight,
                        ImageDepth = 8,
                        ImageChannel = 1,
                        StrideBytesPerRow = _state.ViewWidth
                    };

                    // 应用亮度对比度调整
                    // 对比度转换：-100 到 100 映射到 0.0 到 2.0
                    double contrastFactor = 1.0 + (_state.Contrast / 100.0);
                    ImageToneOps.AdjustBrightnessContrastInplace(tempDto, _state.Brightness, contrastFactor);
                }

                // 4. 编码为图像
                var stream = EncodeImage(outputPtr, _state.ViewWidth, _state.ViewHeight);
                
                Marshal.FreeHGlobal((IntPtr)outputPtr);

                // 4. 显示
                BitmapImage bmp = new BitmapImage();
                bmp.BeginInit();
                bmp.CacheOption = BitmapCacheOption.OnLoad;
                bmp.StreamSource = stream;
                bmp.EndInit();

                _imageControl.Source = bmp;
            }
            catch (Exception ex)
            {
                StatusChanged?.Invoke(this, $"错误: {ex.Message}");
            }
        }

        private MemoryStream EncodeImage(byte* ptr, int width, int height)
        {
            return ImageHelper.EncodeImage(ptr, width, height);
        }

        private void UpdateTransform()
        {
            if (_imageTransform != null)
            {
                _imageTransform.X = _offsetX;
                _imageTransform.Y = _offsetY;
            }
        }

        private void UpdateStatus()
        {
            var status = $"缩放: {_state.Scale:F2}x | 中心: ({_state.CenterX}, {_state.CenterY}) | 旋转: {_state.Rotation}°";
            StatusChanged?.Invoke(this, status);
        }
    }
}

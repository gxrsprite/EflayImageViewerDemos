using SixLabors.ImageSharp.Formats;
using SixLabors.ImageSharp.Formats.Bmp;
using SixLabors.ImageSharp.Formats.Png;
using SixLabors.ImageSharp.PixelFormats;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace WpfMemoryImageViewer;

public unsafe class BigImageViewer
{
    public void* ImagePtr;

    public int ImageWidth;
    public int ImageHeight;

    public int PixelSize = 1;

    public WriteableBitmap Bitmap;

    public int CenterX;
    public int CenterY;

    public double Zoom = 1.0;

    public System.Windows.Controls.Image ImageControl;

    public void Initialize(System.Windows.Controls.Image image)
    {
        ImageControl = image;
    }


    public void UpdateView()
    {
        int viewWidth = (int)ImageControl.ActualWidth;
        int viewHeight = (int)ImageControl.ActualHeight;

        if (viewWidth <= 0 || viewHeight <= 0)
            return;

        int cropWidth = (int)(viewWidth / Zoom);
        int cropHeight = (int)(viewHeight / Zoom);

        if (cropWidth < 1) cropWidth = 1;
        if (cropHeight < 1) cropHeight = 1;

        void* crop = Cropper.CropRegionWithPadding(
            ImagePtr,
            ImageWidth,
            ImageHeight,
            CenterX,
            CenterY,
            cropWidth,
            cropHeight,
            PixelSize,
            0);

        byte* outputPtr = (byte*)crop;

        if (Zoom != 1.0)
        {
            int outSize = viewWidth * viewHeight;

            byte* scaled = (byte*)Marshal.AllocHGlobal(outSize);

            ImageHelper.ScaleBilinear(
                (byte*)crop,
                cropWidth,
                cropHeight,
                scaled,
                viewWidth,
                viewHeight);

            Marshal.FreeHGlobal((IntPtr)crop);

            outputPtr = scaled;

            cropWidth = viewWidth;
            cropHeight = viewHeight;
        }

        var stream = EncodeImage(
            outputPtr,
            cropWidth,
            cropHeight);

        stream.Position = 10;
        File.WriteAllBytes("1.png", stream.ReadAllBytes());

        Marshal.FreeHGlobal((IntPtr)outputPtr);

        BitmapImage bmp = new BitmapImage();

        bmp.BeginInit();
        bmp.CacheOption = BitmapCacheOption.OnLoad;
        bmp.StreamSource = stream;
        bmp.EndInit();

        ImageControl.Source = bmp;

    }

    public static unsafe MemoryStream EncodeImage(
       byte* ptr,
       int width,
       int height)
    {
        return ImageHelper.EncodeImage(ptr, width, height);
    }



}
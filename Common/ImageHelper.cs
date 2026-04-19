

using SixLabors.ImageSharp.PixelFormats;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

public unsafe class ImageHelper
{
    /// <summary>
    /// 行拷贝版
    /// </summary>
    public static unsafe void* CropRegionWithPadding(
    void* source,
    int imageWidth,
    int imageHeight,
    int centerX,
    int centerY,
    int cropWidth,
    int cropHeight,
    int pixelSize,
    int strideBytesPerRow
)
    {
        if (strideBytesPerRow == 0)
            strideBytesPerRow = imageWidth * pixelSize;

        int dstStride = cropWidth * pixelSize;

        byte* src = (byte*)source;

        byte* dst = (byte*)Marshal.AllocHGlobal(cropHeight * dstStride);

        int startX = centerX - cropWidth / 2;
        int startY = centerY - cropHeight / 2;

        for (int y = 0; y < cropHeight; y++)
        {
            int srcY = startY + y;

            byte* dstRow = dst + y * dstStride;

            if (srcY < 0 || srcY >= imageHeight)
            {
                Unsafe.InitBlock(dstRow, 255, (uint)dstStride);
                continue;
            }

            int srcX0 = startX;
            int srcX1 = startX + cropWidth;

            int copyX0 = srcX0 < 0 ? 0 : srcX0;
            int copyX1 = srcX1 > imageWidth ? imageWidth : srcX1;

            int copyWidth = copyX1 - copyX0;

            if (copyWidth <= 0)
            {
                Unsafe.InitBlock(dstRow, 255, (uint)dstStride);
                continue;
            }

            int leftPad = (copyX0 - srcX0) * pixelSize;

            if (leftPad > 0)
                Unsafe.InitBlock(dstRow, 255, (uint)leftPad);

            byte* srcRow = src + srcY * strideBytesPerRow + copyX0 * pixelSize;

            int copyBytes = copyWidth * pixelSize;

            Buffer.MemoryCopy(
                srcRow,
                dstRow + leftPad,
                dstStride - leftPad,
                copyBytes);

            int rightPad = dstStride - leftPad - copyBytes;

            if (rightPad > 0)
                Unsafe.InitBlock(dstRow + leftPad + copyBytes, 255, (uint)rightPad);
        }

        return dst;
    }

    public static byte* Rotate90CCW(
            byte* source,
            int width,
            int height)
    {
        if (source == null)
            throw new ArgumentNullException(nameof(source));

        // 新图尺寸：高度和宽度对调
        int newWidth = height;
        int newHeight = width;

        // 分配目标内存
        int newSize = newWidth * newHeight;
        byte* rotated = (byte*)Marshal.AllocHGlobal(newSize);
        if (rotated == null)
            throw new OutOfMemoryException();

        // 执行逆时针旋转
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                byte pixel = source[y * width + x];

                int newX = y;
                int newY = newHeight - 1 - x;

                rotated[newY * newWidth + newX] = pixel;
            }
        }

        return rotated;
    }


    public static unsafe void ScaleBilinear(
    byte* src,
    int srcWidth,
    int srcHeight,
    byte* dst,
    int dstWidth,
    int dstHeight)
    {
        float scaleX = (float)srcWidth / dstWidth;
        float scaleY = (float)srcHeight / dstHeight;

        // for (int y = 0; y < dstHeight; y++)
        Parallel.For(0, dstHeight, y =>
        {
            float fy = y * scaleY;
            int y0 = (int)fy;
            int y1 = y0 + 1;
            if (y1 >= srcHeight) y1 = srcHeight - 1;

            float dy = fy - y0;

            byte* row0 = src + y0 * srcWidth;
            byte* row1 = src + y1 * srcWidth;

            byte* dstRow = dst + y * dstWidth;

            for (int x = 0; x < dstWidth; x++)
            {
                float fx = x * scaleX;

                int x0 = (int)fx;
                int x1 = x0 + 1;
                if (x1 >= srcWidth) x1 = srcWidth - 1;

                float dx = fx - x0;

                float v =
                    row0[x0] * (1 - dx) * (1 - dy) +
                    row0[x1] * dx * (1 - dy) +
                    row1[x0] * (1 - dx) * dy +
                    row1[x1] * dx * dy;

                dstRow[x] = (byte)v;
            }
        });
    }

    /// <summary>
    /// 编码为png图像流
    /// </summary>
    /// <returns></returns>
    public static unsafe MemoryStream EncodeImage(
       byte* ptr,
       int width,
       int height)
    {
        MemoryStream ms = new MemoryStream();
        PngEncoder.EncodeGray8((void*)ptr, width, height, ms);
        return ms;
    }

    static unsafe MemoryStream EncodeWithImageSharp(
    byte* ptr,
    int width,
    int height)
    {
        var img = SixLabors.ImageSharp.Image.LoadPixelData<L8>(
            new ReadOnlySpan<byte>(ptr, width * height),
            width,
            height);

        var ms = new MemoryStream();

        img.Save(ms, new SixLabors.ImageSharp.Formats.Png.PngEncoder());//new BmpEncoder()

        ms.Position = 0;

        return ms;
    }

    //static unsafe MemoryStream EncodeWithOpenCv(
    //byte* ptr,
    //int width,
    //int height)
    //{
    //    using var mat = new Mat(
    //        height,
    //        width,
    //        MatType.CV_8UC1,
    //        (IntPtr)ptr);

    //    Cv2.ImEncode(".png", mat, out byte[] data);

    //    return new MemoryStream(data);
    //}
}
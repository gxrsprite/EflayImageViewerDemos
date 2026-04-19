using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;

namespace WpfMemoryImageViewer;

internal unsafe class Cropper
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

    /// <summary>
    /// 标准版
    /// </summary>
    /// <returns></returns>
    public static unsafe void* CropRegionWithPaddingStandard(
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

        int cropSizeBytes = cropWidth * cropHeight * pixelSize;

        byte* dest = (byte*)Marshal.AllocHGlobal(cropSizeBytes);

        byte fill = pixelSize == 1 ? (byte)255 : (byte)0;

        for (int i = 0; i < cropSizeBytes; i++)
            dest[i] = fill;

        int startX = centerX - cropWidth / 2;
        int startY = centerY - cropHeight / 2;

        byte* src = (byte*)source;

        for (int y = 0; y < cropHeight; y++)
        {
            int srcY = startY + y;
            if (srcY < 0 || srcY >= imageHeight)
                continue;

            byte* srcRow = src + srcY * strideBytesPerRow;

            for (int x = 0; x < cropWidth; x++)
            {
                int srcX = startX + x;
                if (srcX < 0 || srcX >= imageWidth)
                    continue;

                byte* srcPixel = srcRow + srcX * pixelSize;
                byte* dstPixel = dest + (y * cropWidth + x) * pixelSize;
                //Debug.WriteLine(*srcPixel);
                if (pixelSize == 1)
                    *dstPixel = *srcPixel;
                else
                    *(ushort*)dstPixel = *(ushort*)srcPixel;
            }
        }

        return dest;
    }
}

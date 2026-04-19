using System;
using System.Runtime.InteropServices;

namespace Ruifei.ImageDtoOps;

/// <summary>
/// 面向显示链路的图像算子。
/// 当前先聚焦：
/// - 灰度图 8/16bit -> 显示用 Gray8
/// - 自动或手动指定显示范围
/// </summary>
public static unsafe class ImageDisplayOps
{
    /// <summary>
    /// 把 8bit / 16bit 单通道灰度图转换为显示用 8bit 灰度图。
    /// 若未指定 min/max，则自动使用当前图像统计范围。
    /// </summary>
    public static ImageDataDto ToDisplayGray8(
        ImageDataDto src,
        int? minValue = null,
        int? maxValue = null,
        MemoryConvertType convertType = MemoryConvertType.AsSame)
    {
        ImageDataDtoHelper.Validate(src);
        ValidateGrayInput(src);

        int min = minValue ?? 0;
        int max = maxValue ?? GetDefaultDisplayMax(src);

        if (max <= min)
            max = min + 1;

        bool outputManaged = ResolveOutputManaged(src, convertType);
        return CreateGray8FromRange(src, min, max, outputManaged);
    }

    private static int GetDefaultDisplayMax(ImageDataDto src)
    {
        int effectiveDepth = src.RealDepth > 0 ? src.RealDepth : src.ImageDepth;
        effectiveDepth = Math.Clamp(effectiveDepth, 1, src.ImageDepth);

        return effectiveDepth switch
        {
            <= 8 => 255,
            _ => (1 << effectiveDepth) - 1
        };
    }

    private static void ValidateGrayInput(ImageDataDto src)
    {
        if (src.ImageChannel != 1)
            throw new NotSupportedException("ToDisplayGray8 only supports grayscale images.");

        if (src.ImageDepth != 8 && src.ImageDepth != 16)
            throw new NotSupportedException("ToDisplayGray8 only supports 8/16-bit images.");
    }

    internal static bool ResolveOutputManaged(ImageDataDto src, MemoryConvertType convertType)
    {
        return convertType switch
        {
            MemoryConvertType.AsSame => src.ImageMemoryMode == ImageMemoryMode.Managed,
            MemoryConvertType.ToManaged => true,
            MemoryConvertType.ToUnmanaged => false,
            _ => throw new ArgumentOutOfRangeException(nameof(convertType))
        };
    }

    internal static ImageDataDto CreateGray8FromRange(
        ImageDataDto src,
        double minValue,
        double maxValue,
        bool outputManaged)
    {
        if (maxValue <= minValue)
            throw new ArgumentOutOfRangeException(nameof(maxValue), "maxValue must be greater than minValue.");

        int width = src.ImageWidth;
        int height = src.ImageHeight;
        int dstStride = checked(width * src.ImageChannel);
        int dstBytes = checked(dstStride * height);
        int srcStride = ImageDataDtoHelper.GetStrideBytesPerRow(src);
        int alphaBytes = ImageDataDtoOpsHelper.HasAnyAlpha(src) ? ImageDataDtoHelper.GetAlphaBufferSize(src) : 0;

        IntPtr dstImage = IntPtr.Zero;
        IntPtr dstAlpha = IntPtr.Zero;
        byte[]? dstImageManaged = null;
        byte[]? dstAlphaManaged = null;

        try
        {
            if (outputManaged)
            {
                dstImageManaged = new byte[dstBytes];
                if (alphaBytes > 0)
                    dstAlphaManaged = ImageDataDtoOpsHelper.CopyAlphaToManaged(src);

                fixed (byte* pDst = dstImageManaged)
                {
                    ConvertCore(src, srcStride, pDst, dstStride, minValue, maxValue);
                }
            }
            else
            {
                dstImage = (IntPtr)NativeMemory.Alloc((nuint)dstBytes);
                if (alphaBytes > 0)
                {
                    dstAlpha = (IntPtr)NativeMemory.Alloc((nuint)alphaBytes);
                    CopyAlphaToPointer(src, (byte*)dstAlpha.ToPointer(), alphaBytes);
                }

                ConvertCore(src, srcStride, (byte*)dstImage.ToPointer(), dstStride, minValue, maxValue);
            }

            return new ImageDataDto
            {
                ImageWidth = width,
                ImageHeight = height,
                ImageDepth = 8,
                RealDepth = 8,
                Image = dstImage,
                ImageBytes = dstImageManaged,
                Alpha = dstAlpha,
                AlphaBytes = dstAlphaManaged,
                ImageChannel = src.ImageChannel,
                StrideBytesPerRow = dstStride,
                ImageMemoryMode = outputManaged ? ImageMemoryMode.Managed : ImageMemoryMode.Owned,
                AlphaMemoryMode = alphaBytes > 0
                    ? (outputManaged ? ImageMemoryMode.Managed : ImageMemoryMode.Owned)
                    : ImageMemoryMode.None
            };
        }
        catch
        {
            if (dstImage != IntPtr.Zero)
                NativeMemory.Free(dstImage.ToPointer());

            if (dstAlpha != IntPtr.Zero)
                NativeMemory.Free(dstAlpha.ToPointer());

            throw;
        }
    }

    private static unsafe void ConvertCore(
        ImageDataDto src,
        int srcStride,
        byte* dst,
        int dstStride,
        double minValue,
        double maxValue)
    {
        if (src.ImageMemoryMode == ImageMemoryMode.Managed)
        {
            fixed (byte* pSrc = src.ImageBytes!)
            {
                ConvertFromPointer(pSrc, src.ImageDepth, src.ImageWidth, src.ImageHeight, srcStride, dst, dstStride, minValue, maxValue);
            }
            return;
        }

        ConvertFromPointer((byte*)src.Image.ToPointer(), src.ImageDepth, src.ImageWidth, src.ImageHeight, srcStride, dst, dstStride, minValue, maxValue);
    }

    private static unsafe void ConvertFromPointer(
        byte* src,
        int srcDepth,
        int width,
        int height,
        int srcStride,
        byte* dst,
        int dstStride,
        double minValue,
        double maxValue)
    {
        double range = maxValue - minValue;
        int rowValidBytes = width;

        if (srcDepth == 8)
        {
            for (int y = 0; y < height; y++)
            {
                byte* srcRow = src + y * srcStride;
                byte* dstRow = dst + y * dstStride;

                for (int x = 0; x < width; x++)
                {
                    dstRow[x] = MapToByte(srcRow[x], minValue, range);
                }

                ImageDataDtoOpsHelper.ZeroPadding(dstRow, rowValidBytes, dstStride);
            }

            return;
        }

        ushort* src16 = (ushort*)src;
        int srcStrideU16 = srcStride / sizeof(ushort);

        for (int y = 0; y < height; y++)
        {
            ushort* srcRow = src16 + y * srcStrideU16;
            byte* dstRow = dst + y * dstStride;

            for (int x = 0; x < width; x++)
            {
                dstRow[x] = MapToByte(srcRow[x], minValue, range);
            }

            ImageDataDtoOpsHelper.ZeroPadding(dstRow, rowValidBytes, dstStride);
        }
    }

    private static unsafe void CopyAlphaToPointer(ImageDataDto src, byte* dstAlpha, int alphaBytes)
    {
        if (src.AlphaMemoryMode == ImageMemoryMode.Managed)
        {
            fixed (byte* pAlpha = src.AlphaBytes!)
            {
                Buffer.MemoryCopy(pAlpha, dstAlpha, alphaBytes, alphaBytes);
            }
        }
        else
        {
            Buffer.MemoryCopy(src.Alpha.ToPointer(), dstAlpha, alphaBytes, alphaBytes);
        }
    }

    internal static byte MapToByte(double value, double minValue, double range)
    {
        if (value <= minValue)
            return 0;

        double upper = minValue + range;
        if (value >= upper)
            return 255;

        double normalized = (value - minValue) / range;
        int mapped = (int)Math.Round(normalized * 255.0, MidpointRounding.AwayFromZero);

        if (mapped <= 0) return 0;
        if (mapped >= 255) return 255;
        return (byte)mapped;
    }
}

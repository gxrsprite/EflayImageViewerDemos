using System;

namespace Ruifei.ImageDtoOps;

/// <summary>
/// 图像亮度 / 对比度调整算子。
///
/// 推荐公式：
/// dst = (src - pivot) * contrast + pivot + brightness
///
/// 其中：
/// - brightness：亮度偏移，正值变亮，负值变暗
/// - contrast：对比度系数，1.0 不变，>1 增强，<1 降低
/// - pivot：对比度拉伸中心，通常取图像灰度范围中点
///
/// 说明：
/// - 支持 8bit / 16bit
/// - 支持托管 / 非托管内存
/// - 默认返回新的托管 DTO
/// - Inplace 版本直接覆盖原图
/// </summary>
public static class ImageToneOps
{
    /// <summary>
    /// 调整图像亮度与对比度。
    /// pivot 自动使用当前图像灰度范围中点。
    /// </summary>
    public static ImageDataDto AdjustBrightnessContrast(
        ImageDataDto src,
        double brightness,
        double contrast)
    {
        ImageDataDtoHelper.Validate(src);

        double pivot = GetDefaultPivot(src);

        var dst = ImageDataDtoHelper.CreateManagedOutputLike(src, copyAlpha: true);
        AdjustBrightnessContrastCore(src, dst, brightness, contrast, pivot);
        return dst;
    }

    /// <summary>
    /// 原地调整图像亮度与对比度。
    /// pivot 自动使用当前图像灰度范围中点。
    /// </summary>
    public static void AdjustBrightnessContrastInplace(
        ImageDataDto src,
        double brightness,
        double contrast)
    {
        ImageDataDtoHelper.Validate(src);

        double pivot = GetDefaultPivot(src);
        AdjustBrightnessContrastCore(src, src, brightness, contrast, pivot);
    }

    /// <summary>
    /// 调整图像亮度与对比度，并显式指定 pivot。
    /// </summary>
    public static ImageDataDto AdjustBrightnessContrast(
        ImageDataDto src,
        double brightness,
        double contrast,
        double pivot)
    {
        ImageDataDtoHelper.Validate(src);

        var dst = ImageDataDtoHelper.CreateManagedOutputLike(src, copyAlpha: true);
        AdjustBrightnessContrastCore(src, dst, brightness, contrast, pivot);
        return dst;
    }

    /// <summary>
    /// 原地调整图像亮度与对比度，并显式指定 pivot。
    /// </summary>
    public static void AdjustBrightnessContrastInplace(
        ImageDataDto src,
        double brightness,
        double contrast,
        double pivot)
    {
        ImageDataDtoHelper.Validate(src);
        AdjustBrightnessContrastCore(src, src, brightness, contrast, pivot);
    }

    private static unsafe void AdjustBrightnessContrastCore(
        ImageDataDto src,
        ImageDataDto dst,
        double brightness,
        double contrast,
        double pivot)
    {
        ImageDataDtoOpsHelper.ValidateSameShape(src, dst);

        int scalarCountPerRow = ImageDataDtoOpsHelper.GetScalarCountPerRow(src);
        int rowValidBytes = ImageDataDtoOpsHelper.GetRowValidBytes(src);
        int height = src.ImageHeight;
        int srcStride = ImageDataDtoHelper.GetStrideBytesPerRow(src);
        int dstStride = ImageDataDtoHelper.GetStrideBytesPerRow(dst);

        if (src.ImageDepth == 8)
        {
            if (src.ImageMemoryMode == ImageMemoryMode.Managed &&
                dst.ImageMemoryMode == ImageMemoryMode.Managed)
            {
                fixed (byte* pSrc = src.ImageBytes!)
                fixed (byte* pDst = dst.ImageBytes!)
                {
                    Adjust8(pSrc, srcStride, pDst, dstStride,
                        scalarCountPerRow, rowValidBytes, height,
                        brightness, contrast, pivot);
                }
            }
            else if (src.ImageMemoryMode == ImageMemoryMode.Managed)
            {
                fixed (byte* pSrc = src.ImageBytes!)
                {
                    byte* pDst = (byte*)dst.Image.ToPointer();
                    Adjust8(pSrc, srcStride, pDst, dstStride,
                        scalarCountPerRow, rowValidBytes, height,
                        brightness, contrast, pivot);
                }
            }
            else if (dst.ImageMemoryMode == ImageMemoryMode.Managed)
            {
                byte* pSrc = (byte*)src.Image.ToPointer();
                fixed (byte* pDst = dst.ImageBytes!)
                {
                    Adjust8(pSrc, srcStride, pDst, dstStride,
                        scalarCountPerRow, rowValidBytes, height,
                        brightness, contrast, pivot);
                }
            }
            else
            {
                byte* pSrc = (byte*)src.Image.ToPointer();
                byte* pDst = (byte*)dst.Image.ToPointer();
                Adjust8(pSrc, srcStride, pDst, dstStride,
                    scalarCountPerRow, rowValidBytes, height,
                    brightness, contrast, pivot);
            }
        }
        else if (src.ImageDepth == 16)
        {
            if (src.ImageMemoryMode == ImageMemoryMode.Managed &&
                dst.ImageMemoryMode == ImageMemoryMode.Managed)
            {
                fixed (byte* pSrcBytes = src.ImageBytes!)
                fixed (byte* pDstBytes = dst.ImageBytes!)
                {
                    Adjust16((ushort*)pSrcBytes, srcStride, (ushort*)pDstBytes, dstStride,
                        scalarCountPerRow, rowValidBytes, height,
                        brightness, contrast, pivot);
                }
            }
            else if (src.ImageMemoryMode == ImageMemoryMode.Managed)
            {
                fixed (byte* pSrcBytes = src.ImageBytes!)
                {
                    ushort* pSrc = (ushort*)pSrcBytes;
                    ushort* pDst = (ushort*)dst.Image.ToPointer();
                    Adjust16(pSrc, srcStride, pDst, dstStride,
                        scalarCountPerRow, rowValidBytes, height,
                        brightness, contrast, pivot);
                }
            }
            else if (dst.ImageMemoryMode == ImageMemoryMode.Managed)
            {
                ushort* pSrc = (ushort*)src.Image.ToPointer();
                fixed (byte* pDstBytes = dst.ImageBytes!)
                {
                    Adjust16(pSrc, srcStride, (ushort*)pDstBytes, dstStride,
                        scalarCountPerRow, rowValidBytes, height,
                        brightness, contrast, pivot);
                }
            }
            else
            {
                ushort* pSrc = (ushort*)src.Image.ToPointer();
                ushort* pDst = (ushort*)dst.Image.ToPointer();
                Adjust16(pSrc, srcStride, pDst, dstStride,
                    scalarCountPerRow, rowValidBytes, height,
                    brightness, contrast, pivot);
            }
        }
        else
        {
            throw new NotSupportedException("Only ImageDepth 8/16 is supported.");
        }
    }

    private static unsafe void Adjust8(
        byte* src, int srcStride,
        byte* dst, int dstStride,
        int scalarCountPerRow,
        int rowValidBytes,
        int height,
        double brightness,
        double contrast,
        double pivot)
    {
        for (int y = 0; y < height; y++)
        {
            byte* s = src + y * srcStride;
            byte* d = dst + y * dstStride;

            for (int i = 0; i < scalarCountPerRow; i++)
            {
                double v = (s[i] - pivot) * contrast + pivot + brightness;
                d[i] = ClampToByte(v);
            }

            ImageDataDtoOpsHelper.ZeroPadding(d, rowValidBytes, dstStride);
        }
    }

    private static unsafe void Adjust16(
        ushort* src, int srcStrideBytes,
        ushort* dst, int dstStrideBytes,
        int scalarCountPerRow,
        int rowValidBytes,
        int height,
        double brightness,
        double contrast,
        double pivot)
    {
        int srcStride = srcStrideBytes / sizeof(ushort);
        int dstStride = dstStrideBytes / sizeof(ushort);

        for (int y = 0; y < height; y++)
        {
            ushort* s = src + y * srcStride;
            ushort* d = dst + y * dstStride;

            for (int i = 0; i < scalarCountPerRow; i++)
            {
                double v = (s[i] - pivot) * contrast + pivot + brightness;
                d[i] = ClampToUShort(v);
            }

            ImageDataDtoOpsHelper.ZeroPadding((byte*)d, rowValidBytes, dstStrideBytes);
        }
    }

    /// <summary>
    /// 获取默认 pivot。
    /// 优先按 RealDepth 计算中点；若 RealDepth 非法，则退回到 ImageDepth 对应中点。
    /// </summary>
    private static double GetDefaultPivot(ImageDataDto src)
    {
        if (src.RealDepth >= 1 && src.RealDepth <= 16)
        {
            int maxByRealDepth = (1 << src.RealDepth) - 1;
            return maxByRealDepth / 2.0;
        }

        return src.ImageDepth switch
        {
            8 => 255.0 / 2.0,
            16 => 65535.0 / 2.0,
            _ => throw new NotSupportedException("Only ImageDepth 8/16 is supported.")
        };
    }

    private static byte ClampToByte(double value)
    {
        double rounded = Math.Round(value, MidpointRounding.AwayFromZero);

        if (rounded <= 0) return 0;
        if (rounded >= 255) return 255;
        return (byte)rounded;
    }

    private static ushort ClampToUShort(double value)
    {
        double rounded = Math.Round(value, MidpointRounding.AwayFromZero);

        if (rounded <= 0) return 0;
        if (rounded >= 65535) return 65535;
        return (ushort)rounded;
    }

}

public static class ImageToneParameterHelper
{
    /// <summary>
    /// 把前端亮度滑块 [-100,100] 映射到真实 brightness 偏移量。
    /// </summary>
    public static double MapBrightnessSlider(int sliderValue, int imageDepth, int realDepth = 0)
    {
        sliderValue = Math.Clamp(sliderValue, -100, 100);

        double maxValue;
        if (realDepth >= 1 && realDepth <= 16)
        {
            maxValue = (1 << realDepth) - 1;
        }
        else
        {
            maxValue = imageDepth == 8 ? 255.0 : 65535.0;
        }

        return sliderValue / 100.0 * maxValue;
    }

    /// <summary>
    /// 把前端对比度滑块 [-100,100] 映射到真实 contrast 系数。
    /// 0 -> 1.0
    /// 100 -> 2.0
    /// -100 -> 0.5
    /// </summary>
    public static double MapContrastSlider(int sliderValue)
    {
        sliderValue = Math.Clamp(sliderValue, -100, 100);
        return Math.Pow(2.0, sliderValue / 100.0);
    }
}
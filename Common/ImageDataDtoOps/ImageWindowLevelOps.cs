using System;

namespace Ruifei.ImageDtoOps;

/// <summary>
/// Window / Level 显示算子。
/// 输出固定为 8bit 单通道显示灰度图。
/// </summary>
public static unsafe class ImageWindowLevelOps
{
    /// <summary>
    /// 按窗位 / 窗宽把灰度图映射为显示用 Gray8。
    /// windowCenter / windowWidth 使用源图像的灰度值域。
    /// </summary>
    public static ImageDataDto Apply(
        ImageDataDto src,
        double windowCenter,
        double windowWidth,
        MemoryConvertType convertType = MemoryConvertType.AsSame)
    {
        ImageDataDtoHelper.Validate(src);

        if (src.ImageChannel != 1)
            throw new NotSupportedException("Window/Level only supports grayscale images.");

        if (src.ImageDepth != 8 && src.ImageDepth != 16)
            throw new NotSupportedException("Window/Level only supports 8/16-bit images.");

        if (windowWidth <= 0)
            throw new ArgumentOutOfRangeException(nameof(windowWidth), "windowWidth must be > 0.");

        double halfWidth = windowWidth / 2.0;
        double minValue = windowCenter - halfWidth;
        double maxValue = windowCenter + halfWidth;

        if (maxValue <= minValue)
            maxValue = minValue + 1.0;

        bool outputManaged = ImageDisplayOps.ResolveOutputManaged(src, convertType);
        return ImageDisplayOps.CreateGray8FromRange(src, minValue, maxValue, outputManaged);
    }

    /// <summary>
    /// 对 8bit 灰度图原地应用 window/level。
    /// 输入若不是 8bit Gray8，则抛异常。
    /// </summary>
    public static void ApplyInplace(
        ImageDataDto src,
        double windowCenter,
        double windowWidth)
    {
        ImageDataDtoHelper.Validate(src);

        if (src.ImageChannel != 1 || src.ImageDepth != 8)
            throw new NotSupportedException("ApplyInplace only supports 8-bit grayscale images.");

        if (windowWidth <= 0)
            throw new ArgumentOutOfRangeException(nameof(windowWidth), "windowWidth must be > 0.");

        double halfWidth = windowWidth / 2.0;
        double minValue = windowCenter - halfWidth;
        double maxValue = windowCenter + halfWidth;
        double range = Math.Max(1.0, maxValue - minValue);
        int stride = ImageDataDtoHelper.GetStrideBytesPerRow(src);

        if (src.ImageMemoryMode == ImageMemoryMode.Managed)
        {
            fixed (byte* pImage = src.ImageBytes!)
            {
                ApplyInplaceCore(pImage, src.ImageWidth, src.ImageHeight, stride, minValue, range);
            }

            return;
        }

        ApplyInplaceCore((byte*)src.Image.ToPointer(), src.ImageWidth, src.ImageHeight, stride, minValue, range);
    }

    private static unsafe void ApplyInplaceCore(
        byte* image,
        int width,
        int height,
        int stride,
        double minValue,
        double range)
    {
        for (int y = 0; y < height; y++)
        {
            byte* row = image + y * stride;
            for (int x = 0; x < width; x++)
            {
                row[x] = ImageDisplayOps.MapToByte(row[x], minValue, range);
            }
        }
    }
}

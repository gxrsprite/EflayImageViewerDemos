using System;
using System.Runtime.InteropServices;

namespace Ruifei.ImageDtoOps;

/// <summary>
/// 图像算子内部辅助方法。
/// 这里不放具体算法，只放：
/// 1）输入一致性校验
/// 2）输出 DTO 创建
/// 3）Alpha 拷贝
/// 4）一些常用尺寸计算
/// </summary>
internal static class ImageDataDtoOpsHelper
{
    /// <summary>
    /// 获取每行“有效图像数据”的字节数。
    /// 注意：这不是 stride，而是不含 padding 的有效数据大小。
    /// 例如：
    /// - 灰度8bit：width * 1 * 1
    /// - 灰度16bit：width * 1 * 2
    /// - RGB8bit：width * 3 * 1
    /// </summary>
    public static int GetRowValidBytes(ImageDataDto src)
    {
        if (src == null) throw new ArgumentNullException(nameof(src));

        checked
        {
            return src.ImageWidth * src.ImageChannel * src.ImageDepth / 8;
        }
    }

    /// <summary>
    /// 获取每行标量元素数。
    /// 对于 8bit/16bit 图像，本方法返回的是“像素通道元素数量”，不是字节数。
    /// 例如：
    /// - 灰度图：width
    /// - RGB 图：width * 3
    /// 
    /// InRange 这类按元素比较的算法会用到它。
    /// </summary>
    public static int GetScalarCountPerRow(ImageDataDto src)
    {
        if (src == null) throw new ArgumentNullException(nameof(src));

        checked
        {
            return src.ImageWidth * src.ImageChannel;
        }
    }

    /// <summary>
    /// 判断图像是否带 Alpha 平面。
    /// Alpha 固定视为独立 8bit 单通道平面。
    /// </summary>
    public static bool HasAnyAlpha(ImageDataDto src)
    {
        if (src == null) throw new ArgumentNullException(nameof(src));

        return src.Alpha != IntPtr.Zero ||
               (src.AlphaBytes != null && src.AlphaBytes.Length > 0);
    }

    /// <summary>
    /// 校验两个输入图像是否形状一致，可用于逐元素运算。
    /// 要求：
    /// - Width 相同
    /// - Height 相同
    /// - Channel 相同
    /// - Depth 相同
    /// </summary>
    public static void ValidateSameShape(ImageDataDto src1, ImageDataDto src2)
    {
        ImageDataDtoHelper.Validate(src1);
        ImageDataDtoHelper.Validate(src2);

        if (src1.ImageWidth != src2.ImageWidth)
            throw new ArgumentException("ImageWidth mismatch.");

        if (src1.ImageHeight != src2.ImageHeight)
            throw new ArgumentException("ImageHeight mismatch.");

        if (src1.ImageChannel != src2.ImageChannel)
            throw new ArgumentException("ImageChannel mismatch.");

        if (src1.ImageDepth != src2.ImageDepth)
            throw new ArgumentException("ImageDepth mismatch.");
    }

    /// <summary>
    /// 把源图 Alpha 平面拷贝成托管数组。
    /// 若源图没有 Alpha，则返回 null。
    /// </summary>
    public static byte[]? CopyAlphaToManaged(ImageDataDto src)
    {
        if (!HasAnyAlpha(src))
            return null;

        int alphaBytes = ImageDataDtoHelper.GetAlphaBufferSize(src);
        byte[] managedAlpha = new byte[alphaBytes];

        if (src.Alpha != IntPtr.Zero)
        {
            Marshal.Copy(src.Alpha, managedAlpha, 0, alphaBytes);
        }
        else
        {
            Buffer.BlockCopy(src.AlphaBytes!, 0, managedAlpha, 0, alphaBytes);
        }

        return managedAlpha;
    }

    /// <summary>
    /// 把一行 padding 区域清零。
    /// 这样可避免输出图中 padding 区域残留未初始化数据。
    /// </summary>
    public static unsafe void ZeroPadding(byte* rowPtr, int validBytes, int strideBytes)
    {
        int padding = strideBytes - validBytes;
        if (padding <= 0) return;

        byte* p = rowPtr + validBytes;
        for (int i = 0; i < padding; i++)
        {
            p[i] = 0;
        }
    }
}
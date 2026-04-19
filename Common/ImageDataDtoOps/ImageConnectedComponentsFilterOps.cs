using System;
using System.Runtime.InteropServices;

namespace YWTK.ImageDtoOps;

/// <summary>
/// 连通域后处理辅助算子。
/// </summary>
public unsafe static class ImageConnectedComponentsFilterOps
{
    /// <summary>
    /// 按最小面积保留前景连通域，输出二值图。
    /// 保留面积 >= minArea 的连通域，其余清零。
    /// </summary>
    public static ImageDataDto KeepComponentsByMinArea(
        ImageDataDto src,
        int minArea,
        Connectivity connectivity = Connectivity.Connectivity8,
        MemoryConvertType memoryConvertType = MemoryConvertType.AsSame)
    {
        if (minArea < 0)
            throw new ArgumentOutOfRangeException(nameof(minArea));

        var cc = ImageConnectedComponentsOps.ConnectedComponentsWithStats(src, connectivity);
        return BuildBinaryMaskFromStats(src, cc, s => s.Area >= minArea, memoryConvertType);
    }

    /// <summary>
    /// 按面积范围保留连通域，输出二值图。
    /// </summary>
    public static ImageDataDto KeepComponentsByAreaRange(
        ImageDataDto src,
        int minArea,
        int maxArea,
        Connectivity connectivity = Connectivity.Connectivity8,
        MemoryConvertType memoryConvertType = MemoryConvertType.AsSame)
    {
        if (minArea < 0) throw new ArgumentOutOfRangeException(nameof(minArea));
        if (maxArea < minArea) throw new ArgumentOutOfRangeException(nameof(maxArea));

        var cc = ImageConnectedComponentsOps.ConnectedComponentsWithStats(src, connectivity);
        return BuildBinaryMaskFromStats(src, cc, s => s.Area >= minArea && s.Area <= maxArea, memoryConvertType);
    }

    private static ImageDataDto BuildBinaryMaskFromStats(
        ImageDataDto src,
        ConnectedComponentsResult cc,
        Func<ConnectedComponentStat, bool> predicate,
        MemoryConvertType memoryConvertType)
    {
        ImageDataDtoHelper.Validate(src);

        if (src.ImageDepth != 8 || src.ImageChannel != 1)
            throw new NotSupportedException("Only 8bit single-channel image is supported.");

        bool outputManaged = memoryConvertType switch
        {
            MemoryConvertType.ToManaged => true,
            MemoryConvertType.ToUnmanaged => false,
            MemoryConvertType.AsSame => src.ImageMemoryMode == ImageMemoryMode.Managed,
            _ => throw new ArgumentOutOfRangeException(nameof(memoryConvertType))
        };

        int stride = ImageDataDtoHelper.GetStrideBytesPerRow(src);
        int size = stride * src.ImageHeight;

        var dst = outputManaged
            ? new ImageDataDto
            {
                ImageWidth = src.ImageWidth,
                ImageHeight = src.ImageHeight,
                ImageDepth = 8,
                RealDepth = src.RealDepth,
                ImageChannel = 1,
                StrideBytesPerRow = stride,
                ImageMemoryMode = ImageMemoryMode.Managed,
                ImageBytes = new byte[size]
            }
            : new ImageDataDto
            {
                ImageWidth = src.ImageWidth,
                ImageHeight = src.ImageHeight,
                ImageDepth = 8,
                RealDepth = src.RealDepth,
                ImageChannel = 1,
                StrideBytesPerRow = stride,
                ImageMemoryMode = ImageMemoryMode.Owned,
                Image = (IntPtr)NativeMemory.Alloc((nuint)size)
            };

        bool[] keep = new bool[Math.Max(cc.LabelCount, 1)];
        foreach (var s in cc.Stats)
        {
            if (predicate(s))
                keep[s.Label] = true;
        }

        unsafe
        {
            if (dst.ImageMemoryMode == ImageMemoryMode.Managed)
            {
                byte[] outBytes = dst.ImageBytes!;
                for (int y = 0; y < cc.Height; y++)
                {
                    int row = y * cc.Width;
                    int outRow = y * stride;

                    for (int x = 0; x < cc.Width; x++)
                    {
                        int label = cc.Labels[row + x];
                        outBytes[outRow + x] = (label > 0 && keep[label]) ? (byte)255 : (byte)0;
                    }
                }
            }
            else
            {
                byte* pDst = (byte*)dst.Image.ToPointer();

                for (int y = 0; y < cc.Height; y++)
                {
                    int row = y * cc.Width;
                    byte* dRow = pDst + y * stride;

                    for (int x = 0; x < cc.Width; x++)
                    {
                        int label = cc.Labels[row + x];
                        dRow[x] = (label > 0 && keep[label]) ? (byte)255 : (byte)0;
                    }
                }
            }
        }

        return dst;
    }
}
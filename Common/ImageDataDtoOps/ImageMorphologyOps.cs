using Ruifei.ImageDtoOps;
using System;
using System.Runtime.InteropServices;

namespace YWTK.ImageDtoOps;

/// <summary>
/// 形态学操作类型
/// </summary>
public enum MorphologyOp
{
    Open = 0,
    Close = 1,
    Gradient = 2,
    TopHat = 3,
    BlackHat = 4
}

/// <summary>
/// 整数点
/// </summary>
public readonly struct IntPoint
{
    public IntPoint(int x, int y)
    {
        X = x;
        Y = y;
    }

    public int X { get; }
    public int Y { get; }
}

/// <summary>
/// 整数矩形，Width/Height 为非负。
/// </summary>
public readonly struct IntRect
{
    public IntRect(int x, int y, int width, int height)
    {
        X = x;
        Y = y;
        Width = width;
        Height = height;
    }

    public int X { get; }
    public int Y { get; }
    public int Width { get; }
    public int Height { get; }

    public override string ToString()
        => $"X={X}, Y={Y}, Width={Width}, Height={Height}";
}


/// <summary>
/// 形态学算子（纯 C# 版本）
///
/// 当前支持：
/// - Erode
/// - Dilate
/// - MorphologyEx(Open/Close/Gradient/TopHat/BlackHat)
///
/// 说明：
/// 1. 当前 kernel 为矩形窗口
/// 2. kernel 宽高必须为正奇数
/// 3. 边界处理策略：裁剪到图像范围内，只统计有效区域
/// 4. 对多通道图像按“每个通道元素”独立处理
/// </summary>
public static class ImageMorphologyOps
{
    #region Public API

    public static ImageDataDto Erode(
        ImageDataDto src,
        int kernelWidth,
        int kernelHeight,
        MemoryConvertType memoryConvertType = MemoryConvertType.AsSame)
    {
        ImageDataDtoHelper.Validate(src);
        ValidateKernel(kernelWidth, kernelHeight);

        var dst = CreateOutputLike(src, memoryConvertType);
        try
        {
            ErodeCore(src, dst, kernelWidth, kernelHeight);
            return dst;
        }
        catch
        {
            dst.Dispose();
            throw;
        }
    }

    public static void ErodeInplace(
        ImageDataDto src,
        int kernelWidth,
        int kernelHeight)
    {
        ImageDataDtoHelper.Validate(src);
        ValidateKernel(kernelWidth, kernelHeight);

        using var tmp = Erode(src, kernelWidth, kernelHeight, MemoryConvertType.AsSame);
        CopyImageData(tmp, src);
    }

    public static ImageDataDto Dilate(
        ImageDataDto src,
        int kernelWidth,
        int kernelHeight,
        MemoryConvertType memoryConvertType = MemoryConvertType.AsSame)
    {
        ImageDataDtoHelper.Validate(src);
        ValidateKernel(kernelWidth, kernelHeight);

        var dst = CreateOutputLike(src, memoryConvertType);
        try
        {
            DilateCore(src, dst, kernelWidth, kernelHeight);
            return dst;
        }
        catch
        {
            dst.Dispose();
            throw;
        }
    }

    public static void DilateInplace(
        ImageDataDto src,
        int kernelWidth,
        int kernelHeight)
    {
        ImageDataDtoHelper.Validate(src);
        ValidateKernel(kernelWidth, kernelHeight);

        using var tmp = Dilate(src, kernelWidth, kernelHeight, MemoryConvertType.AsSame);
        CopyImageData(tmp, src);
    }

    public static ImageDataDto MorphologyEx(
        ImageDataDto src,
        MorphologyOp op,
        int kernelWidth,
        int kernelHeight,
        MemoryConvertType memoryConvertType = MemoryConvertType.AsSame)
    {
        ImageDataDtoHelper.Validate(src);
        ValidateKernel(kernelWidth, kernelHeight);

        return op switch
        {
            MorphologyOp.Open => MorphOpen(src, kernelWidth, kernelHeight, memoryConvertType),
            MorphologyOp.Close => MorphClose(src, kernelWidth, kernelHeight, memoryConvertType),
            MorphologyOp.Gradient => MorphGradient(src, kernelWidth, kernelHeight, memoryConvertType),
            MorphologyOp.TopHat => MorphTopHat(src, kernelWidth, kernelHeight, memoryConvertType),
            MorphologyOp.BlackHat => MorphBlackHat(src, kernelWidth, kernelHeight, memoryConvertType),
            _ => throw new ArgumentOutOfRangeException(nameof(op))
        };
    }

    public static void MorphologyExInplace(
        ImageDataDto src,
        MorphologyOp op,
        int kernelWidth,
        int kernelHeight)
    {
        using var tmp = MorphologyEx(src, op, kernelWidth, kernelHeight, MemoryConvertType.AsSame);
        CopyImageData(tmp, src);
    }

    #endregion

    #region MorphologyEx implementations

    private static ImageDataDto MorphOpen(
        ImageDataDto src,
        int kernelWidth,
        int kernelHeight,
        MemoryConvertType memoryConvertType)
    {
        using var eroded = Erode(src, kernelWidth, kernelHeight, MemoryConvertType.AsSame);
        return Dilate(eroded, kernelWidth, kernelHeight, memoryConvertType);
    }

    private static ImageDataDto MorphClose(
        ImageDataDto src,
        int kernelWidth,
        int kernelHeight,
        MemoryConvertType memoryConvertType)
    {
        using var dilated = Dilate(src, kernelWidth, kernelHeight, MemoryConvertType.AsSame);
        return Erode(dilated, kernelWidth, kernelHeight, memoryConvertType);
    }

    private static ImageDataDto MorphGradient(
        ImageDataDto src,
        int kernelWidth,
        int kernelHeight,
        MemoryConvertType memoryConvertType)
    {
        using var dilated = Dilate(src, kernelWidth, kernelHeight, MemoryConvertType.AsSame);
        using var eroded = Erode(src, kernelWidth, kernelHeight, MemoryConvertType.AsSame);

        return ImageMathOps.Subtract(dilated, eroded, ArithmeticOverflowMode.Saturate);
    }

    private static ImageDataDto MorphTopHat(
        ImageDataDto src,
        int kernelWidth,
        int kernelHeight,
        MemoryConvertType memoryConvertType)
    {
        using var opened = MorphOpen(src, kernelWidth, kernelHeight, MemoryConvertType.AsSame);
        return ImageMathOps.Subtract(src, opened, ArithmeticOverflowMode.Saturate);
    }

    private static ImageDataDto MorphBlackHat(
        ImageDataDto src,
        int kernelWidth,
        int kernelHeight,
        MemoryConvertType memoryConvertType)
    {
        using var closed = MorphClose(src, kernelWidth, kernelHeight, MemoryConvertType.AsSame);
        return ImageMathOps.Subtract(closed, src, ArithmeticOverflowMode.Saturate);
    }

    #endregion

    #region Core

    private static unsafe void ErodeCore(
        ImageDataDto src,
        ImageDataDto dst,
        int kernelWidth,
        int kernelHeight)
    {
        ValidateSameShape(src, dst);

        if (src.ImageDepth == 8)
        {
            Dispatch8(src, dst, kernelWidth, kernelHeight, isErode: true);
        }
        else if (src.ImageDepth == 16)
        {
            Dispatch16(src, dst, kernelWidth, kernelHeight, isErode: true);
        }
        else
        {
            throw new NotSupportedException("Only ImageDepth 8/16 is supported.");
        }
    }

    private static unsafe void DilateCore(
        ImageDataDto src,
        ImageDataDto dst,
        int kernelWidth,
        int kernelHeight)
    {
        ValidateSameShape(src, dst);

        if (src.ImageDepth == 8)
        {
            Dispatch8(src, dst, kernelWidth, kernelHeight, isErode: false);
        }
        else if (src.ImageDepth == 16)
        {
            Dispatch16(src, dst, kernelWidth, kernelHeight, isErode: false);
        }
        else
        {
            throw new NotSupportedException("Only ImageDepth 8/16 is supported.");
        }
    }

    private static unsafe void Dispatch8(
        ImageDataDto src,
        ImageDataDto dst,
        int kernelWidth,
        int kernelHeight,
        bool isErode)
    {
        int width = src.ImageWidth;
        int height = src.ImageHeight;
        int channels = src.ImageChannel;
        int srcStride = ImageDataDtoHelper.GetStrideBytesPerRow(src);
        int dstStride = ImageDataDtoHelper.GetStrideBytesPerRow(dst);

        if (src.ImageMemoryMode == ImageMemoryMode.Managed &&
            dst.ImageMemoryMode == ImageMemoryMode.Managed)
        {
            fixed (byte* pSrc = src.ImageBytes!)
            fixed (byte* pDst = dst.ImageBytes!)
            {
                Process8(
                    pSrc, srcStride,
                    pDst, dstStride,
                    width, height, channels,
                    kernelWidth, kernelHeight,
                    isErode);
            }
        }
        else if (src.ImageMemoryMode == ImageMemoryMode.Managed)
        {
            fixed (byte* pSrc = src.ImageBytes!)
            {
                byte* pDst = (byte*)dst.Image.ToPointer();
                Process8(
                    pSrc, srcStride,
                    pDst, dstStride,
                    width, height, channels,
                    kernelWidth, kernelHeight,
                    isErode);
            }
        }
        else if (dst.ImageMemoryMode == ImageMemoryMode.Managed)
        {
            byte* pSrc = (byte*)src.Image.ToPointer();
            fixed (byte* pDst = dst.ImageBytes!)
            {
                Process8(
                    pSrc, srcStride,
                    pDst, dstStride,
                    width, height, channels,
                    kernelWidth, kernelHeight,
                    isErode);
            }
        }
        else
        {
            byte* pSrc = (byte*)src.Image.ToPointer();
            byte* pDst = (byte*)dst.Image.ToPointer();
            Process8(
                pSrc, srcStride,
                pDst, dstStride,
                width, height, channels,
                kernelWidth, kernelHeight,
                isErode);
        }
    }

    private static unsafe void Dispatch16(
        ImageDataDto src,
        ImageDataDto dst,
        int kernelWidth,
        int kernelHeight,
        bool isErode)
    {
        int width = src.ImageWidth;
        int height = src.ImageHeight;
        int channels = src.ImageChannel;
        int srcStrideBytes = ImageDataDtoHelper.GetStrideBytesPerRow(src);
        int dstStrideBytes = ImageDataDtoHelper.GetStrideBytesPerRow(dst);

        if (src.ImageMemoryMode == ImageMemoryMode.Managed &&
            dst.ImageMemoryMode == ImageMemoryMode.Managed)
        {
            fixed (byte* pSrcBytes = src.ImageBytes!)
            fixed (byte* pDstBytes = dst.ImageBytes!)
            {
                Process16(
                    (ushort*)pSrcBytes, srcStrideBytes,
                    (ushort*)pDstBytes, dstStrideBytes,
                    width, height, channels,
                    kernelWidth, kernelHeight,
                    isErode);
            }
        }
        else if (src.ImageMemoryMode == ImageMemoryMode.Managed)
        {
            fixed (byte* pSrcBytes = src.ImageBytes!)
            {
                ushort* pDst = (ushort*)dst.Image.ToPointer();
                Process16(
                    (ushort*)pSrcBytes, srcStrideBytes,
                    pDst, dstStrideBytes,
                    width, height, channels,
                    kernelWidth, kernelHeight,
                    isErode);
            }
        }
        else if (dst.ImageMemoryMode == ImageMemoryMode.Managed)
        {
            ushort* pSrc = (ushort*)src.Image.ToPointer();
            fixed (byte* pDstBytes = dst.ImageBytes!)
            {
                Process16(
                    pSrc, srcStrideBytes,
                    (ushort*)pDstBytes, dstStrideBytes,
                    width, height, channels,
                    kernelWidth, kernelHeight,
                    isErode);
            }
        }
        else
        {
            ushort* pSrc = (ushort*)src.Image.ToPointer();
            ushort* pDst = (ushort*)dst.Image.ToPointer();
            Process16(
                pSrc, srcStrideBytes,
                pDst, dstStrideBytes,
                width, height, channels,
                kernelWidth, kernelHeight,
                isErode);
        }
    }

    private static unsafe void Process8(
        byte* src,
        int srcStride,
        byte* dst,
        int dstStride,
        int width,
        int height,
        int channels,
        int kernelWidth,
        int kernelHeight,
        bool isErode)
    {
        int rx = kernelWidth / 2;
        int ry = kernelHeight / 2;
        int validBytesPerRow = width * channels;

        for (int y = 0; y < height; y++)
        {
            byte* dRow = dst + y * dstStride;

            int y0 = Math.Max(0, y - ry);
            int y1 = Math.Min(height - 1, y + ry);

            for (int x = 0; x < width; x++)
            {
                int x0 = Math.Max(0, x - rx);
                int x1 = Math.Min(width - 1, x + rx);

                for (int c = 0; c < channels; c++)
                {
                    byte best = isErode ? byte.MaxValue : byte.MinValue;

                    for (int ky = y0; ky <= y1; ky++)
                    {
                        byte* sRow = src + ky * srcStride;

                        for (int kx = x0; kx <= x1; kx++)
                        {
                            byte v = sRow[kx * channels + c];

                            if (isErode)
                            {
                                if (v < best) best = v;
                            }
                            else
                            {
                                if (v > best) best = v;
                            }
                        }
                    }

                    dRow[x * channels + c] = best;
                }
            }

            ImageDataDtoOpsHelper.ZeroPadding(dRow, validBytesPerRow, dstStride);
        }
    }

    private static unsafe void Process16(
        ushort* src,
        int srcStrideBytes,
        ushort* dst,
        int dstStrideBytes,
        int width,
        int height,
        int channels,
        int kernelWidth,
        int kernelHeight,
        bool isErode)
    {
        int srcStride = srcStrideBytes / sizeof(ushort);
        int dstStride = dstStrideBytes / sizeof(ushort);

        int rx = kernelWidth / 2;
        int ry = kernelHeight / 2;
        int validBytesPerRow = width * channels * sizeof(ushort);

        for (int y = 0; y < height; y++)
        {
            ushort* dRow = dst + y * dstStride;

            int y0 = Math.Max(0, y - ry);
            int y1 = Math.Min(height - 1, y + ry);

            for (int x = 0; x < width; x++)
            {
                int x0 = Math.Max(0, x - rx);
                int x1 = Math.Min(width - 1, x + rx);

                for (int c = 0; c < channels; c++)
                {
                    ushort best = isErode ? ushort.MaxValue : ushort.MinValue;

                    for (int ky = y0; ky <= y1; ky++)
                    {
                        ushort* sRow = src + ky * srcStride;

                        for (int kx = x0; kx <= x1; kx++)
                        {
                            ushort v = sRow[kx * channels + c];

                            if (isErode)
                            {
                                if (v < best) best = v;
                            }
                            else
                            {
                                if (v > best) best = v;
                            }
                        }
                    }

                    dRow[x * channels + c] = best;
                }
            }

            ImageDataDtoOpsHelper.ZeroPadding((byte*)dRow, validBytesPerRow, dstStrideBytes);
        }
    }

    #endregion

    #region Helper

    private static void ValidateKernel(int kernelWidth, int kernelHeight)
    {
        if (kernelWidth <= 0 || kernelHeight <= 0)
            throw new ArgumentOutOfRangeException("kernelWidth/kernelHeight must be > 0.");

        if ((kernelWidth & 1) == 0 || (kernelHeight & 1) == 0)
            throw new ArgumentException("kernelWidth/kernelHeight must be odd.");
    }

    private static void ValidateSameShape(ImageDataDto src, ImageDataDto dst)
    {
        ImageDataDtoHelper.Validate(src);
        ImageDataDtoHelper.Validate(dst);

        if (src.ImageWidth != dst.ImageWidth)
            throw new ArgumentException("ImageWidth mismatch.");

        if (src.ImageHeight != dst.ImageHeight)
            throw new ArgumentException("ImageHeight mismatch.");

        if (src.ImageChannel != dst.ImageChannel)
            throw new ArgumentException("ImageChannel mismatch.");

        if (src.ImageDepth != dst.ImageDepth)
            throw new ArgumentException("ImageDepth mismatch.");
    }

    private static ImageDataDto CreateOutputLike(
        ImageDataDto src,
        MemoryConvertType memoryConvertType)
    {
        bool outputManaged = ResolveOutputManaged(src, memoryConvertType);
        int imageBytes = ImageDataDtoHelper.GetImageBufferSize(src);
        int alphaBytes = ImageDataDtoOpsHelper.HasAnyAlpha(src)
            ? ImageDataDtoHelper.GetAlphaBufferSize(src)
            : 0;

        if (outputManaged)
        {
            byte[] managedImage = new byte[imageBytes];
            byte[]? managedAlpha = alphaBytes > 0
                ? ImageDataDtoOpsHelper.CopyAlphaToManaged(src)
                : null;

            return new ImageDataDto
            {
                ImageWidth = src.ImageWidth,
                ImageHeight = src.ImageHeight,
                ImageDepth = src.ImageDepth,
                RealDepth = src.RealDepth,
                Image = IntPtr.Zero,
                ImageBytes = managedImage,
                Alpha = IntPtr.Zero,
                AlphaBytes = managedAlpha,
                ImageChannel = src.ImageChannel,
                StrideBytesPerRow = ImageDataDtoHelper.GetStrideBytesPerRow(src),
                ImageMemoryMode = ImageMemoryMode.Managed,
                AlphaMemoryMode = managedAlpha != null ? ImageMemoryMode.Managed : ImageMemoryMode.None
            };
        }
        else
        {
            unsafe
            {
                IntPtr imagePtr = IntPtr.Zero;
                IntPtr alphaPtr = IntPtr.Zero;

                try
                {
                    imagePtr = (IntPtr)NativeMemory.Alloc((nuint)imageBytes);

                    if (alphaBytes > 0)
                    {
                        alphaPtr = (IntPtr)NativeMemory.Alloc((nuint)alphaBytes);

                        if (src.AlphaMemoryMode == ImageMemoryMode.Managed)
                        {
                            fixed (byte* pAlpha = src.AlphaBytes!)
                            {
                                Buffer.MemoryCopy(pAlpha, alphaPtr.ToPointer(), alphaBytes, alphaBytes);
                            }
                        }
                        else
                        {
                            Buffer.MemoryCopy(src.Alpha.ToPointer(), alphaPtr.ToPointer(), alphaBytes, alphaBytes);
                        }
                    }

                    return new ImageDataDto
                    {
                        ImageWidth = src.ImageWidth,
                        ImageHeight = src.ImageHeight,
                        ImageDepth = src.ImageDepth,
                        RealDepth = src.RealDepth,
                        Image = imagePtr,
                        ImageBytes = null,
                        Alpha = alphaPtr,
                        AlphaBytes = null,
                        ImageChannel = src.ImageChannel,
                        StrideBytesPerRow = ImageDataDtoHelper.GetStrideBytesPerRow(src),
                        ImageMemoryMode = ImageMemoryMode.Owned,
                        AlphaMemoryMode = alphaPtr != IntPtr.Zero ? ImageMemoryMode.Owned : ImageMemoryMode.None
                    };
                }
                catch
                {
                    if (imagePtr != IntPtr.Zero)
                        NativeMemory.Free(imagePtr.ToPointer());

                    if (alphaPtr != IntPtr.Zero)
                        NativeMemory.Free(alphaPtr.ToPointer());

                    throw;
                }
            }
        }
    }

    private static bool ResolveOutputManaged(ImageDataDto src, MemoryConvertType memoryConvertType)
    {
        return memoryConvertType switch
        {
            MemoryConvertType.ToManaged => true,
            MemoryConvertType.ToUnmanaged => false,
            MemoryConvertType.AsSame => src.ImageMemoryMode == ImageMemoryMode.Managed,
            _ => throw new ArgumentOutOfRangeException(nameof(memoryConvertType))
        };
    }

    /// <summary>
    /// 把 tmp 图像数据拷贝回 dst。用于 Inplace。
    /// 要求两者 shape 一致。
    /// </summary>
    private static unsafe void CopyImageData(ImageDataDto src, ImageDataDto dst)
    {
        ValidateSameShape(src, dst);

        int bytes = ImageDataDtoHelper.GetImageBufferSize(src);

        if (src.ImageMemoryMode == ImageMemoryMode.Managed &&
            dst.ImageMemoryMode == ImageMemoryMode.Managed)
        {
            Buffer.BlockCopy(src.ImageBytes!, 0, dst.ImageBytes!, 0, bytes);
        }
        else if (src.ImageMemoryMode == ImageMemoryMode.Managed)
        {
            fixed (byte* pSrc = src.ImageBytes!)
            {
                Buffer.MemoryCopy(pSrc, dst.Image.ToPointer(), bytes, bytes);
            }
        }
        else if (dst.ImageMemoryMode == ImageMemoryMode.Managed)
        {
            Marshal.Copy(src.Image, dst.ImageBytes!, 0, bytes);
        }
        else
        {
            Buffer.MemoryCopy(src.Image.ToPointer(), dst.Image.ToPointer(), bytes, bytes);
        }
    }

    #endregion
}

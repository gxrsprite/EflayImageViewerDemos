using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.Intrinsics;
using System.Runtime.Intrinsics.X86;
using System.Runtime.InteropServices;

public static unsafe class ImageDataDtoNormalizeHelper
{
    #region Public API

    /// <summary>
    /// 保持输入的 ImageDepth / RealDepth 做归一化。
    /// 例如：
    /// 16bit + RealDepth=12 => 输出仍为 16bit + RealDepth=12，范围映射到 0~4095
    /// 8bit + RealDepth=8 => 输出仍为 8bit + RealDepth=8，范围映射到 0~255
    /// </summary>
    public static ImageDataDto NormalizeKeepRealDepth(
        ImageDataDto src,
        int minValue,
        int maxValue,
        MemoryConvertType memoryConvertType = MemoryConvertType.AsSame)
    {
        ImageDataDtoHelper.Validate(src);

        if (maxValue <= minValue)
            throw new ArgumentOutOfRangeException(nameof(maxValue), "maxValue must be greater than minValue.");

        if (src.RealDepth <= 0 || src.RealDepth > src.ImageDepth)
            throw new ArgumentOutOfRangeException(nameof(src.RealDepth), "RealDepth must be in (0, ImageDepth].");

        bool outputManaged = ResolveOutputManaged(src, memoryConvertType);

        if (src.HasUnmanagedImage)
        {
            return NormalizeKeepRealDepthFromPointer(
                src,
                src.Image.ToPointer(),
                src.HasUnmanagedAlpha ? src.Alpha.ToPointer() : null,
                minValue,
                maxValue,
                outputManaged);
        }

        fixed (byte* pImage = src.ImageBytes!)
        fixed (byte* pAlpha = src.AlphaBytes ?? Array.Empty<byte>())
        {
            return NormalizeKeepRealDepthFromPointer(
                src,
                pImage,
                src.HasManagedAlpha ? pAlpha : null,
                minValue,
                maxValue,
                outputManaged);
        }
    }

    /// <summary>
    /// 统一归一化到 16bit 容器。
    /// targetRealDepth 可用于指定有效位深，比如 12 / 14 / 16。
    /// 输出：
    /// ImageDepth = 16
    /// RealDepth = targetRealDepth
    /// </summary>
    public static ImageDataDto NormalizeTo16Bit(
        ImageDataDto src,
        int minValue,
        int maxValue,
        int targetRealDepth = 16,
        MemoryConvertType memoryConvertType = MemoryConvertType.AsSame)
    {
        ImageDataDtoHelper.Validate(src);

        if (maxValue <= minValue)
            throw new ArgumentOutOfRangeException(nameof(maxValue), "maxValue must be greater than minValue.");

        if (targetRealDepth <= 0 || targetRealDepth > 16)
            throw new ArgumentOutOfRangeException(nameof(targetRealDepth), "targetRealDepth must be in (0, 16].");

        bool outputManaged = ResolveOutputManaged(src, memoryConvertType);

        if (src.HasUnmanagedImage)
        {
            return NormalizeTo16BitFromPointer(
                src,
                src.Image.ToPointer(),
                src.HasUnmanagedAlpha ? src.Alpha.ToPointer() : null,
                minValue,
                maxValue,
                targetRealDepth,
                outputManaged);
        }

        fixed (byte* pImage = src.ImageBytes!)
        fixed (byte* pAlpha = src.AlphaBytes ?? Array.Empty<byte>())
        {
            return NormalizeTo16BitFromPointer(
                src,
                pImage,
                src.HasManagedAlpha ? pAlpha : null,
                minValue,
                maxValue,
                targetRealDepth,
                outputManaged);
        }
    }

    #endregion

    #region KeepRealDepth

    private static ImageDataDto NormalizeKeepRealDepthFromPointer(
        ImageDataDto src,
        void* srcImagePtr,
        void* srcAlphaPtr,
        int minValue,
        int maxValue,
        bool outputManaged)
    {
        int width = src.ImageWidth;
        int height = src.ImageHeight;
        int channels = src.ImageChannel;

        int srcStride = ImageDataDtoHelper.GetStrideBytesPerRow(src);
        int srcAlphaStride = ImageDataDtoHelper.GetAlphaStrideBytesPerRow(src);

        int dstDepth = src.ImageDepth;
        int dstRealDepth = src.RealDepth;
        int dstStride = checked(width * channels * (dstDepth / 8));
        int dstImageBytes = checked(dstStride * height);
        int dstAlphaBytes = src.HasAnyAlpha ? checked(width * height) : 0;

        int maxOutput = GetMaxValueByRealDepth(dstRealDepth);
        int range = maxValue - minValue;

        IntPtr dstImage = IntPtr.Zero;
        IntPtr dstAlpha = IntPtr.Zero;
        byte[]? dstImageManaged = null;
        byte[]? dstAlphaManaged = null;

        try
        {
            if (outputManaged)
            {
                dstImageManaged = new byte[dstImageBytes];
                if (dstAlphaBytes > 0)
                    dstAlphaManaged = new byte[dstAlphaBytes];

                fixed (byte* pDstImage = dstImageManaged)
                fixed (byte* pDstAlpha = dstAlphaManaged ?? Array.Empty<byte>())
                {
                    NormalizeCore(
                        srcImagePtr,
                        width,
                        height,
                        channels,
                        src.ImageDepth,
                        srcStride,
                        pDstImage,
                        dstDepth,
                        dstStride,
                        minValue,
                        range,
                        maxOutput);

                    if (srcAlphaPtr != null && dstAlphaManaged != null)
                    {
                        CopyAlphaPlane(
                            (byte*)srcAlphaPtr,
                            width,
                            height,
                            srcAlphaStride,
                            pDstAlpha,
                            width);
                    }
                }
            }
            else
            {
                dstImage = (IntPtr)NativeMemory.Alloc((nuint)dstImageBytes);
                if (dstAlphaBytes > 0)
                    dstAlpha = (IntPtr)NativeMemory.Alloc((nuint)dstAlphaBytes);

                NormalizeCore(
                    srcImagePtr,
                    width,
                    height,
                    channels,
                    src.ImageDepth,
                    srcStride,
                    (byte*)dstImage,
                    dstDepth,
                    dstStride,
                    minValue,
                    range,
                    maxOutput);

                if (srcAlphaPtr != null && dstAlpha != IntPtr.Zero)
                {
                    CopyAlphaPlane(
                        (byte*)srcAlphaPtr,
                        width,
                        height,
                        srcAlphaStride,
                        (byte*)dstAlpha,
                        width);
                }
            }

            return new ImageDataDto
            {
                ImageWidth = width,
                ImageHeight = height,
                ImageDepth = dstDepth,
                RealDepth = dstRealDepth,
                Image = dstImage,
                ImageBytes = dstImageManaged,
                Alpha = dstAlpha,
                AlphaBytes = dstAlphaManaged,
                ImageChannel = channels,
                StrideBytesPerRow = dstStride,
                ImageMemoryMode = outputManaged ? ImageMemoryMode.Managed : ImageMemoryMode.Owned,
                AlphaMemoryMode = dstAlphaBytes > 0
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

    #endregion

    #region NormalizeTo16Bit

    private static ImageDataDto NormalizeTo16BitFromPointer(
        ImageDataDto src,
        void* srcImagePtr,
        void* srcAlphaPtr,
        int minValue,
        int maxValue,
        int targetRealDepth,
        bool outputManaged)
    {
        int width = src.ImageWidth;
        int height = src.ImageHeight;
        int channels = src.ImageChannel;

        int srcStride = ImageDataDtoHelper.GetStrideBytesPerRow(src);
        int srcAlphaStride = ImageDataDtoHelper.GetAlphaStrideBytesPerRow(src);

        int dstDepth = 16;
        int dstRealDepth = targetRealDepth;
        int dstStride = checked(width * channels * 2);
        int dstImageBytes = checked(dstStride * height);
        int dstAlphaBytes = src.HasAnyAlpha ? checked(width * height) : 0;

        int maxOutput = GetMaxValueByRealDepth(dstRealDepth);
        int range = maxValue - minValue;

        IntPtr dstImage = IntPtr.Zero;
        IntPtr dstAlpha = IntPtr.Zero;
        byte[]? dstImageManaged = null;
        byte[]? dstAlphaManaged = null;

        try
        {
            if (outputManaged)
            {
                dstImageManaged = new byte[dstImageBytes];
                if (dstAlphaBytes > 0)
                    dstAlphaManaged = new byte[dstAlphaBytes];

                fixed (byte* pDstImage = dstImageManaged)
                fixed (byte* pDstAlpha = dstAlphaManaged ?? Array.Empty<byte>())
                {
                    NormalizeCore(
                        srcImagePtr,
                        width,
                        height,
                        channels,
                        src.ImageDepth,
                        srcStride,
                        pDstImage,
                        dstDepth,
                        dstStride,
                        minValue,
                        range,
                        maxOutput);

                    if (srcAlphaPtr != null && dstAlphaManaged != null)
                    {
                        CopyAlphaPlane(
                            (byte*)srcAlphaPtr,
                            width,
                            height,
                            srcAlphaStride,
                            pDstAlpha,
                            width);
                    }
                }
            }
            else
            {
                dstImage = (IntPtr)NativeMemory.Alloc((nuint)dstImageBytes);
                if (dstAlphaBytes > 0)
                    dstAlpha = (IntPtr)NativeMemory.Alloc((nuint)dstAlphaBytes);

                NormalizeCore(
                    srcImagePtr,
                    width,
                    height,
                    channels,
                    src.ImageDepth,
                    srcStride,
                    (byte*)dstImage,
                    dstDepth,
                    dstStride,
                    minValue,
                    range,
                    maxOutput);

                if (srcAlphaPtr != null && dstAlpha != IntPtr.Zero)
                {
                    CopyAlphaPlane(
                        (byte*)srcAlphaPtr,
                        width,
                        height,
                        srcAlphaStride,
                        (byte*)dstAlpha,
                        width);
                }
            }

            return new ImageDataDto
            {
                ImageWidth = width,
                ImageHeight = height,
                ImageDepth = dstDepth,
                RealDepth = dstRealDepth,
                Image = dstImage,
                ImageBytes = dstImageManaged,
                Alpha = dstAlpha,
                AlphaBytes = dstAlphaManaged,
                ImageChannel = channels,
                StrideBytesPerRow = dstStride,
                ImageMemoryMode = outputManaged ? ImageMemoryMode.Managed : ImageMemoryMode.Owned,
                AlphaMemoryMode = dstAlphaBytes > 0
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

    #endregion

    #region Core Dispatch

    private static void NormalizeCore(
        void* srcImagePtr,
        int width,
        int height,
        int channels,
        int srcDepth,
        int srcStride,
        byte* dstImagePtr,
        int dstDepth,
        int dstStride,
        int minValue,
        int range,
        int maxOutput)
    {
        if (srcDepth == 8 && dstDepth == 8)
        {
            Normalize8To8((byte*)srcImagePtr, width, height, channels, srcStride,
                dstImagePtr, dstStride, minValue, range, maxOutput);
            return;
        }

        if (srcDepth == 8 && dstDepth == 16)
        {
            Normalize8To16((byte*)srcImagePtr, width, height, channels, srcStride,
                (ushort*)dstImagePtr, dstStride / 2, minValue, range, maxOutput);
            return;
        }

        if (srcDepth == 16 && dstDepth == 16)
        {
            Normalize16To16((ushort*)srcImagePtr, width, height, channels, srcStride / 2,
                (ushort*)dstImagePtr, dstStride / 2, minValue, range, maxOutput);
            return;
        }

        if (srcDepth == 16 && dstDepth == 8)
        {
            Normalize16To8((ushort*)srcImagePtr, width, height, channels, srcStride / 2,
                (byte*)dstImagePtr, dstStride, minValue, range, maxOutput);
            return;
        }

        throw new NotSupportedException($"Unsupported normalize path: {srcDepth} -> {dstDepth}");
    }

    #endregion

    #region 8 -> 8

    private static void Normalize8To8(
        byte* src, int width, int height, int channels, int srcStride,
        byte* dst, int dstStride,
        int minValue, int range, int maxOutput)
    {
        if (range <= 0)
            throw new ArgumentOutOfRangeException(nameof(range));

        int rowBytes = width * channels;

        for (int y = 0; y < height; y++)
        {
            byte* s = src + y * srcStride;
            byte* d = dst + y * dstStride;

            Normalize8To8Row(s, d, rowBytes, minValue, range, maxOutput);
        }
    }

    private static void Normalize8To8Row(
        byte* src, byte* dst, int count,
        int minValue, int range, int maxOutput)
    {
        if (Avx2.IsSupported && count >= 32 && maxOutput <= 255)
        {
            Normalize8To8RowAvx2(src, dst, count, minValue, range, maxOutput);
            return;
        }

        if (Vector.IsHardwareAccelerated && count >= Vector<byte>.Count && maxOutput <= 255)
        {
            Normalize8To8RowVector(src, dst, count, minValue, range, maxOutput);
            return;
        }

        Normalize8To8RowScalar(src, dst, count, minValue, range, maxOutput);
    }

    private static void Normalize8To8RowAvx2(
        byte* src, byte* dst, int count,
        int minValue, int range, int maxOutput)
    {
        // AVX2 对 byte 的逐元素整数除法不方便。
        // 这里采用：
        // 1) 32字节 -> 两组16字节
        // 2) 扩展到 ushort
        // 3) 标量写回 16 个元素
        // 这样虽然不是“最满血”的 AVX2，但加载/扩展是 SIMD，实际仍比纯标量更好。
        int i = 0;
        int simdEnd = count & ~31;

        for (; i < simdEnd; i += 32)
        {
            Vector256<byte> v = Avx.LoadVector256(src + i);

            Vector128<byte> loBytes = v.GetLower();
            Vector128<byte> hiBytes = v.GetUpper();

            Vector256<ushort> lo16 = Avx2.ConvertToVector256Int16(loBytes).AsUInt16();
            Vector256<ushort> hi16 = Avx2.ConvertToVector256Int16(hiBytes).AsUInt16();

            ushort* tmp = stackalloc ushort[32];
            Avx.Store((byte*)tmp, lo16.AsByte());
            Avx.Store((byte*)(tmp + 16), hi16.AsByte());

            for (int k = 0; k < 32; k++)
            {
                int val = tmp[k];
                dst[i + k] = NormalizeScalarToByte(val, minValue, range, maxOutput);
            }
        }

        if (i < count)
        {
            Normalize8To8RowVector(src + i, dst + i, count - i, minValue, range, maxOutput);
        }
    }

    private static void Normalize8To8RowVector(
        byte* src, byte* dst, int count,
        int minValue, int range, int maxOutput)
    {
        int vecSize = Vector<byte>.Count;
        int i = 0;
        int simdEnd = count - (count % vecSize);

        byte[] srcTmp = new byte[vecSize];
        byte[] dstTmp = new byte[vecSize];

        for (; i < simdEnd; i += vecSize)
        {
            fixed (byte* pSrcTmp = srcTmp)
            fixed (byte* pDstTmp = dstTmp)
            {
                Buffer.MemoryCopy(src + i, pSrcTmp, vecSize, vecSize);

                for (int k = 0; k < vecSize; k++)
                {
                    pDstTmp[k] = NormalizeScalarToByte(pSrcTmp[k], minValue, range, maxOutput);
                }

                Buffer.MemoryCopy(pDstTmp, dst + i, vecSize, vecSize);
            }
        }

        if (i < count)
        {
            Normalize8To8RowScalar(src + i, dst + i, count - i, minValue, range, maxOutput);
        }
    }

    private static void Normalize8To8RowScalar(
        byte* src, byte* dst, int count,
        int minValue, int range, int maxOutput)
    {
        for (int i = 0; i < count; i++)
        {
            dst[i] = NormalizeScalarToByte(src[i], minValue, range, maxOutput);
        }
    }

    #endregion

    #region 8 -> 16

    private static void Normalize8To16(
        byte* src, int width, int height, int channels, int srcStride,
        ushort* dst, int dstStrideU16,
        int minValue, int range, int maxOutput)
    {
        if (range <= 0)
            throw new ArgumentOutOfRangeException(nameof(range));

        int rowPixels = width * channels;

        for (int y = 0; y < height; y++)
        {
            byte* s = src + y * srcStride;
            ushort* d = dst + y * dstStrideU16;

            Normalize8To16Row(s, d, rowPixels, minValue, range, maxOutput);
        }
    }

    private static void Normalize8To16Row(
        byte* src, ushort* dst, int count,
        int minValue, int range, int maxOutput)
    {
        if (Avx2.IsSupported && count >= 32)
        {
            Normalize8To16RowAvx2(src, dst, count, minValue, range, maxOutput);
            return;
        }

        if (Vector.IsHardwareAccelerated && count >= Vector<byte>.Count)
        {
            Normalize8To16RowVector(src, dst, count, minValue, range, maxOutput);
            return;
        }

        Normalize8To16RowScalar(src, dst, count, minValue, range, maxOutput);
    }

    private static void Normalize8To16RowAvx2(
        byte* src, ushort* dst, int count,
        int minValue, int range, int maxOutput)
    {
        int i = 0;
        int simdEnd = count & ~31;

        for (; i < simdEnd; i += 32)
        {
            Vector256<byte> v = Avx.LoadVector256(src + i);

            Vector128<byte> loBytes = v.GetLower();
            Vector128<byte> hiBytes = v.GetUpper();

            Vector256<ushort> lo16 = Avx2.ConvertToVector256Int16(loBytes).AsUInt16();
            Vector256<ushort> hi16 = Avx2.ConvertToVector256Int16(hiBytes).AsUInt16();

            ushort* tmp = stackalloc ushort[32];
            Avx.Store((byte*)tmp, lo16.AsByte());
            Avx.Store((byte*)(tmp + 16), hi16.AsByte());

            for (int k = 0; k < 32; k++)
            {
                dst[i + k] = NormalizeScalarToU16(tmp[k], minValue, range, maxOutput);
            }
        }

        if (i < count)
        {
            Normalize8To16RowVector(src + i, dst + i, count - i, minValue, range, maxOutput);
        }
    }

    private static void Normalize8To16RowVector(
        byte* src, ushort* dst, int count,
        int minValue, int range, int maxOutput)
    {
        int vecSize = Vector<byte>.Count;
        int i = 0;
        int simdEnd = count - (count % vecSize);

        byte[] srcTmp = new byte[vecSize];

        for (; i < simdEnd; i += vecSize)
        {
            fixed (byte* pSrcTmp = srcTmp)
            {
                Buffer.MemoryCopy(src + i, pSrcTmp, vecSize, vecSize);

                for (int k = 0; k < vecSize; k++)
                {
                    dst[i + k] = NormalizeScalarToU16(pSrcTmp[k], minValue, range, maxOutput);
                }
            }
        }

        if (i < count)
        {
            Normalize8To16RowScalar(src + i, dst + i, count - i, minValue, range, maxOutput);
        }
    }

    private static void Normalize8To16RowScalar(
        byte* src, ushort* dst, int count,
        int minValue, int range, int maxOutput)
    {
        for (int i = 0; i < count; i++)
        {
            dst[i] = NormalizeScalarToU16(src[i], minValue, range, maxOutput);
        }
    }

    #endregion

    #region 16 -> 16

    private static void Normalize16To16(
        ushort* src, int width, int height, int channels, int srcStrideU16,
        ushort* dst, int dstStrideU16,
        int minValue, int range, int maxOutput)
    {
        if (range <= 0)
            throw new ArgumentOutOfRangeException(nameof(range));

        int rowPixels = width * channels;

        for (int y = 0; y < height; y++)
        {
            ushort* s = src + y * srcStrideU16;
            ushort* d = dst + y * dstStrideU16;

            Normalize16To16Row(s, d, rowPixels, minValue, range, maxOutput);
        }
    }

    private static void Normalize16To16Row(
        ushort* src, ushort* dst, int count,
        int minValue, int range, int maxOutput)
    {
        if (Avx2.IsSupported && count >= 16)
        {
            Normalize16To16RowAvx2(src, dst, count, minValue, range, maxOutput);
            return;
        }

        if (Vector.IsHardwareAccelerated && count >= Vector<ushort>.Count)
        {
            Normalize16To16RowVector(src, dst, count, minValue, range, maxOutput);
            return;
        }

        Normalize16To16RowScalar(src, dst, count, minValue, range, maxOutput);
    }

    private static void Normalize16To16RowAvx2(
        ushort* src, ushort* dst, int count,
        int minValue, int range, int maxOutput)
    {
        int i = 0;
        int simdEnd = count & ~15;

        for (; i < simdEnd; i += 16)
        {
            Vector256<ushort> v = Avx.LoadVector256(src + i);

            ushort* tmp = stackalloc ushort[16];
            Avx.Store((byte*)tmp, v.AsByte());

            for (int k = 0; k < 16; k++)
            {
                dst[i + k] = NormalizeScalarToU16(tmp[k], minValue, range, maxOutput);
            }
        }

        if (i < count)
        {
            Normalize16To16RowVector(src + i, dst + i, count - i, minValue, range, maxOutput);
        }
    }

    private static void Normalize16To16RowVector(
        ushort* src, ushort* dst, int count,
        int minValue, int range, int maxOutput)
    {
        int vecSize = Vector<ushort>.Count;
        int i = 0;
        int simdEnd = count - (count % vecSize);

        ushort[] srcTmp = new ushort[vecSize];

        for (; i < simdEnd; i += vecSize)
        {
            fixed (ushort* pSrcTmp = srcTmp)
            {
                Buffer.MemoryCopy(src + i, pSrcTmp, vecSize * sizeof(ushort), vecSize * sizeof(ushort));

                for (int k = 0; k < vecSize; k++)
                {
                    dst[i + k] = NormalizeScalarToU16(pSrcTmp[k], minValue, range, maxOutput);
                }
            }
        }

        if (i < count)
        {
            Normalize16To16RowScalar(src + i, dst + i, count - i, minValue, range, maxOutput);
        }
    }

    private static void Normalize16To16RowScalar(
        ushort* src, ushort* dst, int count,
        int minValue, int range, int maxOutput)
    {
        for (int i = 0; i < count; i++)
        {
            dst[i] = NormalizeScalarToU16(src[i], minValue, range, maxOutput);
        }
    }

    #endregion

    #region 16 -> 8

    /// <summary>
    /// 给显示/预览用。这里也保留。
    /// maxOutput 一般是 255
    /// </summary>
    private static void Normalize16To8(
        ushort* src, int width, int height, int channels, int srcStrideU16,
        byte* dst, int dstStride,
        int minValue, int range, int maxOutput)
    {
        if (range <= 0)
            throw new ArgumentOutOfRangeException(nameof(range));

        int rowPixels = width * channels;

        for (int y = 0; y < height; y++)
        {
            ushort* s = src + y * srcStrideU16;
            byte* d = dst + y * dstStride;

            Normalize16To8Row(s, d, rowPixels, minValue, range, maxOutput);
        }
    }

    private static void Normalize16To8Row(
        ushort* src, byte* dst, int count,
        int minValue, int range, int maxOutput)
    {
        if (Avx2.IsSupported && count >= 16 && maxOutput <= 255)
        {
            Normalize16To8RowAvx2(src, dst, count, minValue, range, maxOutput);
            return;
        }

        if (Vector.IsHardwareAccelerated && count >= Vector<ushort>.Count && maxOutput <= 255)
        {
            Normalize16To8RowVector(src, dst, count, minValue, range, maxOutput);
            return;
        }

        Normalize16To8RowScalar(src, dst, count, minValue, range, maxOutput);
    }

    private static void Normalize16To8RowAvx2(
        ushort* src, byte* dst, int count,
        int minValue, int range, int maxOutput)
    {
        int i = 0;
        int simdEnd = count & ~15;

        for (; i < simdEnd; i += 16)
        {
            Vector256<ushort> v = Avx.LoadVector256(src + i);

            ushort* tmp = stackalloc ushort[16];
            Avx.Store((byte*)tmp, v.AsByte());

            for (int k = 0; k < 16; k++)
            {
                dst[i + k] = NormalizeScalarToByte(tmp[k], minValue, range, maxOutput);
            }
        }

        if (i < count)
        {
            Normalize16To8RowVector(src + i, dst + i, count - i, minValue, range, maxOutput);
        }
    }

    private static void Normalize16To8RowVector(
        ushort* src, byte* dst, int count,
        int minValue, int range, int maxOutput)
    {
        int vecSize = Vector<ushort>.Count;
        int i = 0;
        int simdEnd = count - (count % vecSize);

        ushort[] srcTmp = new ushort[vecSize];

        for (; i < simdEnd; i += vecSize)
        {
            fixed (ushort* pSrcTmp = srcTmp)
            {
                Buffer.MemoryCopy(src + i, pSrcTmp, vecSize * sizeof(ushort), vecSize * sizeof(ushort));

                for (int k = 0; k < vecSize; k++)
                {
                    dst[i + k] = NormalizeScalarToByte(pSrcTmp[k], minValue, range, maxOutput);
                }
            }
        }

        if (i < count)
        {
            Normalize16To8RowScalar(src + i, dst + i, count - i, minValue, range, maxOutput);
        }
    }

    private static void Normalize16To8RowScalar(
        ushort* src, byte* dst, int count,
        int minValue, int range, int maxOutput)
    {
        for (int i = 0; i < count; i++)
        {
            dst[i] = NormalizeScalarToByte(src[i], minValue, range, maxOutput);
        }
    }

    #endregion

    #region Helpers

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool ResolveOutputManaged(ImageDataDto src, MemoryConvertType memoryConvertType)
    {
        return memoryConvertType switch
        {
            MemoryConvertType.AsSame => src.HasManagedImage,
            MemoryConvertType.ToManaged => true,
            MemoryConvertType.ToUnmanaged => false,
            _ => throw new ArgumentOutOfRangeException(nameof(memoryConvertType))
        };
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int GetMaxValueByRealDepth(int realDepth)
    {
        if (realDepth <= 0 || realDepth > 30)
            throw new ArgumentOutOfRangeException(nameof(realDepth));

        return (1 << realDepth) - 1;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static byte NormalizeScalarToByte(int value, int minValue, int range, int maxOutput)
    {
        if (value <= minValue)
            return 0;

        int upper = minValue + range;
        if (value >= upper)
            return (byte)maxOutput;

        int diff = value - minValue;
        return (byte)((diff * maxOutput + (range >> 1)) / range);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static ushort NormalizeScalarToU16(int value, int minValue, int range, int maxOutput)
    {
        if (value <= minValue)
            return 0;

        int upper = minValue + range;
        if (value >= upper)
            return (ushort)maxOutput;

        int diff = value - minValue;
        return (ushort)((diff * maxOutput + (range >> 1)) / range);
    }

    private static void CopyAlphaPlane(
        byte* srcAlpha,
        int width,
        int height,
        int srcAlphaStride,
        byte* dstAlpha,
        int dstAlphaStride)
    {
        for (int y = 0; y < height; y++)
        {
            byte* srcRow = srcAlpha + y * srcAlphaStride;
            byte* dstRow = dstAlpha + y * dstAlphaStride;
            Buffer.MemoryCopy(srcRow, dstRow, width, width);
        }
    }

    #endregion
}
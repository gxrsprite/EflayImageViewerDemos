using System;
using System.Runtime.Intrinsics;
using System.Runtime.Intrinsics.X86;
using System.Runtime.Intrinsics.Arm;

namespace Ruifei.ImageDtoOps;

/// <summary>
/// 图像范围算子，提供类似 OpenCV inRange 的功能。
/// 
/// 行为：
/// - 当像素值位于 [lower, upper] 区间内时，输出最大值
/// - 否则输出 0
/// 
/// 输出值：
/// - 8bit  => 255 / 0
/// - 16bit => 65535 / 0
/// 
/// 说明：
/// - 默认返回新的托管 DTO
/// - InRangeInplace 会直接覆盖源图
/// </summary>
public static class ImageRangeOps
{
    /// <summary>
    /// 对图像做区间筛选，返回新 DTO。
    /// 
    /// 规则：
    /// lower &lt;= value &lt;= upper → maxValue
    /// 否则 → 0
    /// </summary>
    public static ImageDataDto InRange(ImageDataDto src, int lower, int upper)
    {
        ImageDataDtoHelper.Validate(src);

        if (lower > upper)
            throw new ArgumentException("lower cannot be greater than upper.");

        var dst = ImageDataDtoHelper.CreateManagedOutputLike(src, copyAlpha: true);
        InRangeCore(src, dst, lower, upper);
        return dst;
    }

    /// <summary>
    /// 原地做区间筛选，直接覆盖源图像数据。
    /// </summary>
    public static void InRangeInplace(ImageDataDto src, int lower, int upper)
    {
        ImageDataDtoHelper.Validate(src);

        if (lower > upper)
            throw new ArgumentException("lower cannot be greater than upper.");

        InRangeCore(src, src, lower, upper);
    }

    /// <summary>
    /// 实际核心实现。
    /// 支持：
    /// - src / dst 均可为托管或非托管
    /// - 8bit / 16bit
    /// </summary>
    private static unsafe void InRangeCore(ImageDataDto src, ImageDataDto dst, int lower, int upper)
    {
        ImageDataDtoOpsHelper.ValidateSameShape(src, dst);

        int width = src.ImageWidth;
        int height = src.ImageHeight;
        int channels = src.ImageChannel;
        int srcStride = ImageDataDtoHelper.GetStrideBytesPerRow(src);
        int dstStride = ImageDataDtoHelper.GetStrideBytesPerRow(dst);
        int rowValidBytes = ImageDataDtoOpsHelper.GetRowValidBytes(src);
        int scalarCountPerRow = ImageDataDtoOpsHelper.GetScalarCountPerRow(src);

        if (src.ImageDepth == 8)
        {
            byte lo = (byte)Math.Clamp(lower, 0, 255);
            byte hi = (byte)Math.Clamp(upper, 0, 255);

            if (src.ImageMemoryMode == ImageMemoryMode.Managed &&
                dst.ImageMemoryMode == ImageMemoryMode.Managed)
            {
                fixed (byte* pSrc = src.ImageBytes!)
                fixed (byte* pDst = dst.ImageBytes!)
                {
                    InRange8(pSrc, srcStride, pDst, dstStride, scalarCountPerRow, rowValidBytes, height, lo, hi);
                }
            }
            else if (src.ImageMemoryMode == ImageMemoryMode.Managed)
            {
                fixed (byte* pSrc = src.ImageBytes!)
                {
                    byte* pDst = (byte*)dst.Image.ToPointer();
                    InRange8(pSrc, srcStride, pDst, dstStride, scalarCountPerRow, rowValidBytes, height, lo, hi);
                }
            }
            else if (dst.ImageMemoryMode == ImageMemoryMode.Managed)
            {
                byte* pSrc = (byte*)src.Image.ToPointer();
                fixed (byte* pDst = dst.ImageBytes!)
                {
                    InRange8(pSrc, srcStride, pDst, dstStride, scalarCountPerRow, rowValidBytes, height, lo, hi);
                }
            }
            else
            {
                byte* pSrc = (byte*)src.Image.ToPointer();
                byte* pDst = (byte*)dst.Image.ToPointer();
                InRange8(pSrc, srcStride, pDst, dstStride, scalarCountPerRow, rowValidBytes, height, lo, hi);
            }
        }
        else if (src.ImageDepth == 16)
        {
            ushort lo = (ushort)Math.Clamp(lower, 0, 65535);
            ushort hi = (ushort)Math.Clamp(upper, 0, 65535);

            if (src.ImageMemoryMode == ImageMemoryMode.Managed &&
                dst.ImageMemoryMode == ImageMemoryMode.Managed)
            {
                fixed (byte* pSrcBytes = src.ImageBytes!)
                fixed (byte* pDstBytes = dst.ImageBytes!)
                {
                    InRange16((ushort*)pSrcBytes, srcStride, (ushort*)pDstBytes, dstStride, scalarCountPerRow, rowValidBytes, height, lo, hi);
                }
            }
            else if (src.ImageMemoryMode == ImageMemoryMode.Managed)
            {
                fixed (byte* pSrcBytes = src.ImageBytes!)
                {
                    ushort* pSrc = (ushort*)pSrcBytes;
                    ushort* pDst = (ushort*)dst.Image.ToPointer();
                    InRange16(pSrc, srcStride, pDst, dstStride, scalarCountPerRow, rowValidBytes, height, lo, hi);
                }
            }
            else if (dst.ImageMemoryMode == ImageMemoryMode.Managed)
            {
                ushort* pSrc = (ushort*)src.Image.ToPointer();
                fixed (byte* pDstBytes = dst.ImageBytes!)
                {
                    InRange16(pSrc, srcStride, (ushort*)pDstBytes, dstStride, scalarCountPerRow, rowValidBytes, height, lo, hi);
                }
            }
            else
            {
                ushort* pSrc = (ushort*)src.Image.ToPointer();
                ushort* pDst = (ushort*)dst.Image.ToPointer();
                InRange16(pSrc, srcStride, pDst, dstStride, scalarCountPerRow, rowValidBytes, height, lo, hi);
            }
        }
        else
        {
            throw new NotSupportedException("Only ImageDepth 8/16 is supported.");
        }
    }

    /// <summary>
    /// 8bit InRange。
    /// 输出为 0 或 255。
    /// </summary>
    private static unsafe void InRange8(
        byte* src, int srcStride,
        byte* dst, int dstStride,
        int scalarCountPerRow,
        int rowValidBytes,
        int height,
        byte lower,
        byte upper)
    {
        for (int y = 0; y < height; y++)
        {
            byte* srcRow = src + y * srcStride;
            byte* dstRow = dst + y * dstStride;

            InRange8Row(srcRow, dstRow, scalarCountPerRow, lower, upper);
            ImageDataDtoOpsHelper.ZeroPadding(dstRow, rowValidBytes, dstStride);
        }
    }

    /// <summary>
    /// 16bit InRange。
    /// 输出为 0 或 65535。
    /// </summary>
    private static unsafe void InRange16(
        ushort* src, int srcStrideBytes,
        ushort* dst, int dstStrideBytes,
        int scalarCountPerRow,
        int rowValidBytes,
        int height,
        ushort lower,
        ushort upper)
    {
        int srcStride = srcStrideBytes / sizeof(ushort);
        int dstStride = dstStrideBytes / sizeof(ushort);

        for (int y = 0; y < height; y++)
        {
            ushort* srcRow = src + y * srcStride;
            ushort* dstRow = dst + y * dstStride;

            InRange16Row(srcRow, dstRow, scalarCountPerRow, lower, upper);
            ImageDataDtoOpsHelper.ZeroPadding((byte*)dstRow, rowValidBytes, dstStrideBytes);
        }
    }

    /// <summary>
    /// 单行 8bit InRange，优先走 SIMD，失败或不支持时走标量回落。
    /// 
    /// SIMD 原理：
    /// - 对每个元素 v
    /// - max(v, lower) == v  表示 v >= lower
    /// - min(v, upper) == v  表示 v <= upper
    /// - 两者同时成立 => 在范围内
    /// 
    /// 这样避免了 unsigned 比较在不同指令集上的差异问题。
    /// </summary>
    private static unsafe void InRange8Row(byte* src, byte* dst, int count, byte lower, byte upper)
    {
        int i = 0;

        if (Avx2.IsSupported)
        {
            Vector256<byte> vLower = Vector256.Create(lower);
            Vector256<byte> vUpper = Vector256.Create(upper);

            for (; i <= count - 32; i += 32)
            {
                Vector256<byte> v = Avx.LoadVector256(src + i);
                Vector256<byte> geLower = Avx2.CompareEqual(Avx2.Max(v, vLower), v);
                Vector256<byte> leUpper = Avx2.CompareEqual(Avx2.Min(v, vUpper), v);
                Vector256<byte> mask = Avx2.And(geLower, leUpper);
                Avx.Store(dst + i, mask);
            }
        }
        else if (Sse2.IsSupported)
        {
            Vector128<byte> vLower = Vector128.Create(lower);
            Vector128<byte> vUpper = Vector128.Create(upper);

            for (; i <= count - 16; i += 16)
            {
                Vector128<byte> v = Sse2.LoadVector128(src + i);
                Vector128<byte> geLower = Sse2.CompareEqual(Sse2.Max(v, vLower), v);
                Vector128<byte> leUpper = Sse2.CompareEqual(Sse2.Min(v, vUpper), v);
                Vector128<byte> mask = Sse2.And(geLower, leUpper);
                Sse2.Store(dst + i, mask);
            }
        }
        else if (AdvSimd.IsSupported)
        {
            Vector128<byte> vLower = Vector128.Create(lower);
            Vector128<byte> vUpper = Vector128.Create(upper);

            for (; i <= count - 16; i += 16)
            {
                Vector128<byte> v = AdvSimd.LoadVector128(src + i);
                Vector128<byte> geLower = AdvSimd.CompareEqual(AdvSimd.Max(v, vLower), v);
                Vector128<byte> leUpper = AdvSimd.CompareEqual(AdvSimd.Min(v, vUpper), v);
                Vector128<byte> mask = AdvSimd.And(geLower, leUpper);
                AdvSimd.Store(dst + i, mask);
            }
        }

        for (; i < count; i++)
        {
            byte v = src[i];
            dst[i] = (v >= lower && v <= upper) ? (byte)255 : (byte)0;
        }
    }

    /// <summary>
    /// 单行 16bit InRange，优先走 SIMD，失败或不支持时走标量回落。
    /// 输出为 ushort 掩码：0 或 65535。
    /// </summary>
    private static unsafe void InRange16Row(ushort* src, ushort* dst, int count, ushort lower, ushort upper)
    {
        int i = 0;

        if (Avx2.IsSupported)
        {
            Vector256<ushort> vLower = Vector256.Create(lower);
            Vector256<ushort> vUpper = Vector256.Create(upper);

            for (; i <= count - 16; i += 16)
            {
                Vector256<ushort> v = Avx.LoadVector256(src + i);
                Vector256<ushort> geLower = Avx2.CompareEqual(Avx2.Max(v, vLower).AsInt16(), v.AsInt16()).AsUInt16();
                Vector256<ushort> leUpper = Avx2.CompareEqual(Avx2.Min(v, vUpper).AsInt16(), v.AsInt16()).AsUInt16();
                Vector256<ushort> mask = Avx2.And(geLower, leUpper);
                Avx.Store(dst + i, mask);
            }
        }
        else if (AdvSimd.IsSupported)
        {
            Vector128<ushort> vLower = Vector128.Create(lower);
            Vector128<ushort> vUpper = Vector128.Create(upper);

            for (; i <= count - 8; i += 8)
            {
                Vector128<ushort> v = AdvSimd.LoadVector128(src + i);
                Vector128<ushort> geLower = AdvSimd.CompareEqual(AdvSimd.Max(v, vLower), v);
                Vector128<ushort> leUpper = AdvSimd.CompareEqual(AdvSimd.Min(v, vUpper), v);
                Vector128<ushort> mask = AdvSimd.And(geLower, leUpper);
                AdvSimd.Store(dst + i, mask);
            }
        }

        for (; i < count; i++)
        {
            ushort v = src[i];
            dst[i] = (v >= lower && v <= upper) ? ushort.MaxValue : (ushort)0;
        }
    }
}
using System;
using System.Runtime.Intrinsics;
using System.Runtime.Intrinsics.X86;
using System.Runtime.Intrinsics.Arm;

namespace Ruifei.ImageDtoOps;

/// <summary>
/// 阈值处理算子。
///
/// 支持：
/// - Binary
/// - BinaryInv
/// - Truncate
/// - ToZero
/// - ToZeroInv
///
/// 说明：
/// - 支持 8bit / 16bit
/// - 支持托管 / 非托管内存
/// - 默认返回新的托管 DTO
/// - Inplace 版本会直接覆盖原图数据
/// </summary>
public static class ImageThresholdOps
{
    /// <summary>
    /// 对图像执行阈值处理，返回新的输出 DTO。
    /// </summary>
    public static ImageDataDto Threshold(
        ImageDataDto src,
        int threshold,
        int maxValue,
        ThresholdType type)
    {
        ImageDataDtoHelper.Validate(src);

        var dst = ImageDataDtoHelper.CreateManagedOutputLike(src, copyAlpha: true);
        ThresholdCore(src, dst, threshold, maxValue, type);
        return dst;
    }

    /// <summary>
    /// 对图像原地执行阈值处理。
    /// </summary>
    public static void ThresholdInplace(
        ImageDataDto src,
        int threshold,
        int maxValue,
        ThresholdType type)
    {
        ImageDataDtoHelper.Validate(src);
        ThresholdCore(src, src, threshold, maxValue, type);
    }

    private static unsafe void ThresholdCore(
        ImageDataDto src,
        ImageDataDto dst,
        int threshold,
        int maxValue,
        ThresholdType type)
    {
        ImageDataDtoOpsHelper.ValidateSameShape(src, dst);

        int scalarCountPerRow = ImageDataDtoOpsHelper.GetScalarCountPerRow(src);
        int rowValidBytes = ImageDataDtoOpsHelper.GetRowValidBytes(src);
        int height = src.ImageHeight;
        int srcStride = ImageDataDtoHelper.GetStrideBytesPerRow(src);
        int dstStride = ImageDataDtoHelper.GetStrideBytesPerRow(dst);

        if (src.ImageDepth == 8)
        {
            byte th = (byte)Math.Clamp(threshold, 0, 255);
            byte max = (byte)Math.Clamp(maxValue, 0, 255);

            if (src.ImageMemoryMode == ImageMemoryMode.Managed &&
                dst.ImageMemoryMode == ImageMemoryMode.Managed)
            {
                fixed (byte* pSrc = src.ImageBytes!)
                fixed (byte* pDst = dst.ImageBytes!)
                {
                    Threshold8(pSrc, srcStride, pDst, dstStride, scalarCountPerRow, rowValidBytes, height, th, max, type);
                }
            }
            else if (src.ImageMemoryMode == ImageMemoryMode.Managed)
            {
                fixed (byte* pSrc = src.ImageBytes!)
                {
                    byte* pDst = (byte*)dst.Image.ToPointer();
                    Threshold8(pSrc, srcStride, pDst, dstStride, scalarCountPerRow, rowValidBytes, height, th, max, type);
                }
            }
            else if (dst.ImageMemoryMode == ImageMemoryMode.Managed)
            {
                byte* pSrc = (byte*)src.Image.ToPointer();
                fixed (byte* pDst = dst.ImageBytes!)
                {
                    Threshold8(pSrc, srcStride, pDst, dstStride, scalarCountPerRow, rowValidBytes, height, th, max, type);
                }
            }
            else
            {
                byte* pSrc = (byte*)src.Image.ToPointer();
                byte* pDst = (byte*)dst.Image.ToPointer();
                Threshold8(pSrc, srcStride, pDst, dstStride, scalarCountPerRow, rowValidBytes, height, th, max, type);
            }
        }
        else if (src.ImageDepth == 16)
        {
            ushort th = (ushort)Math.Clamp(threshold, 0, 65535);
            ushort max = (ushort)Math.Clamp(maxValue, 0, 65535);

            if (src.ImageMemoryMode == ImageMemoryMode.Managed &&
                dst.ImageMemoryMode == ImageMemoryMode.Managed)
            {
                fixed (byte* pSrcBytes = src.ImageBytes!)
                fixed (byte* pDstBytes = dst.ImageBytes!)
                {
                    Threshold16((ushort*)pSrcBytes, srcStride, (ushort*)pDstBytes, dstStride, scalarCountPerRow, rowValidBytes, height, th, max, type);
                }
            }
            else if (src.ImageMemoryMode == ImageMemoryMode.Managed)
            {
                fixed (byte* pSrcBytes = src.ImageBytes!)
                {
                    ushort* pSrc = (ushort*)pSrcBytes;
                    ushort* pDst = (ushort*)dst.Image.ToPointer();
                    Threshold16(pSrc, srcStride, pDst, dstStride, scalarCountPerRow, rowValidBytes, height, th, max, type);
                }
            }
            else if (dst.ImageMemoryMode == ImageMemoryMode.Managed)
            {
                ushort* pSrc = (ushort*)src.Image.ToPointer();
                fixed (byte* pDstBytes = dst.ImageBytes!)
                {
                    Threshold16(pSrc, srcStride, (ushort*)pDstBytes, dstStride, scalarCountPerRow, rowValidBytes, height, th, max, type);
                }
            }
            else
            {
                ushort* pSrc = (ushort*)src.Image.ToPointer();
                ushort* pDst = (ushort*)dst.Image.ToPointer();
                Threshold16(pSrc, srcStride, pDst, dstStride, scalarCountPerRow, rowValidBytes, height, th, max, type);
            }
        }
        else
        {
            throw new NotSupportedException("Only ImageDepth 8/16 is supported.");
        }
    }

    private static unsafe void Threshold8(
        byte* src, int srcStride,
        byte* dst, int dstStride,
        int scalarCountPerRow,
        int rowValidBytes,
        int height,
        byte threshold,
        byte maxValue,
        ThresholdType type)
    {
        for (int y = 0; y < height; y++)
        {
            byte* s = src + y * srcStride;
            byte* d = dst + y * dstStride;

            Threshold8Row(s, d, scalarCountPerRow, threshold, maxValue, type);
            ImageDataDtoOpsHelper.ZeroPadding(d, rowValidBytes, dstStride);
        }
    }

    private static unsafe void Threshold16(
        ushort* src, int srcStrideBytes,
        ushort* dst, int dstStrideBytes,
        int scalarCountPerRow,
        int rowValidBytes,
        int height,
        ushort threshold,
        ushort maxValue,
        ThresholdType type)
    {
        int srcStride = srcStrideBytes / sizeof(ushort);
        int dstStride = dstStrideBytes / sizeof(ushort);

        for (int y = 0; y < height; y++)
        {
            ushort* s = src + y * srcStride;
            ushort* d = dst + y * dstStride;

            Threshold16Row(s, d, scalarCountPerRow, threshold, maxValue, type);
            ImageDataDtoOpsHelper.ZeroPadding((byte*)d, rowValidBytes, dstStrideBytes);
        }
    }

    /// <summary>
    /// 8bit 单行阈值处理。
    /// 
    /// 当前仅对 Binary / BinaryInv 做 SIMD。
    /// Truncate / ToZero / ToZeroInv 先走标量，逻辑更直接，后续再按需要继续向量化。
    /// </summary>
    private static unsafe void Threshold8Row(
        byte* src,
        byte* dst,
        int count,
        byte threshold,
        byte maxValue,
        ThresholdType type)
    {
        if (type == ThresholdType.Binary)
        {
            Threshold8BinaryRow(src, dst, count, threshold, maxValue, invert: false);
            return;
        }

        if (type == ThresholdType.BinaryInv)
        {
            Threshold8BinaryRow(src, dst, count, threshold, maxValue, invert: true);
            return;
        }

        for (int i = 0; i < count; i++)
        {
            byte s = src[i];
            dst[i] = type switch
            {
                ThresholdType.Truncate => s > threshold ? threshold : s,
                ThresholdType.ToZero => s > threshold ? s : (byte)0,
                ThresholdType.ToZeroInv => s > threshold ? (byte)0 : s,
                _ => throw new NotSupportedException()
            };
        }
    }

    private static unsafe void Threshold8BinaryRow(
        byte* src,
        byte* dst,
        int count,
        byte threshold,
        byte maxValue,
        bool invert)
    {
        int i = 0;

        if (Avx2.IsSupported)
        {
            Vector256<byte> vTh = Vector256.Create(threshold);
            Vector256<byte> vMax = Vector256.Create(maxValue);
            Vector256<byte> vAllOnes = Vector256.Create((byte)0xFF);

            for (; i <= count - 32; i += 32)
            {
                Vector256<byte> v = Avx.LoadVector256(src + i);

                Vector256<byte> gt = Avx2.AndNot(
                    Avx2.CompareEqual(v, vTh),
                    Avx2.CompareEqual(Avx2.Max(v, vTh), v));

                if (invert)
                    gt = Avx2.Xor(gt, vAllOnes);

                Vector256<byte> result = Avx2.And(gt, vMax);
                Avx.Store(dst + i, result);
            }
        }
        else if (Sse2.IsSupported)
        {
            Vector128<byte> vTh = Vector128.Create(threshold);
            Vector128<byte> vMax = Vector128.Create(maxValue);
            Vector128<byte> vAllOnes = Vector128.Create((byte)0xFF);

            for (; i <= count - 16; i += 16)
            {
                Vector128<byte> v = Sse2.LoadVector128(src + i);

                Vector128<byte> eq = Sse2.CompareEqual(v, vTh);
                Vector128<byte> ge = Sse2.CompareEqual(Sse2.Max(v, vTh), v);
                Vector128<byte> gt = Sse2.AndNot(eq, ge);

                if (invert)
                    gt = Sse2.Xor(gt, vAllOnes);

                Vector128<byte> result = Sse2.And(gt, vMax);
                Sse2.Store(dst + i, result);
            }
        }
        else if (AdvSimd.IsSupported)
        {
            Vector128<byte> vTh = Vector128.Create(threshold);
            Vector128<byte> vMax = Vector128.Create(maxValue);
            Vector128<byte> vAllOnes = Vector128.Create((byte)0xFF);

            for (; i <= count - 16; i += 16)
            {
                Vector128<byte> v = AdvSimd.LoadVector128(src + i);

                // eq: v == threshold
                Vector128<byte> eq = AdvSimd.CompareEqual(v, vTh);

                // ge: v >= threshold
                Vector128<byte> ge = AdvSimd.CompareEqual(AdvSimd.Max(v, vTh), v);

                // gt = ge & (~eq)
                Vector128<byte> notEq = AdvSimd.Xor(eq, vAllOnes);
                Vector128<byte> gt = AdvSimd.And(ge, notEq);

                if (invert)
                    gt = AdvSimd.Xor(gt, vAllOnes);

                Vector128<byte> result = AdvSimd.And(gt, vMax);
                AdvSimd.Store(dst + i, result);
            }
        }

        for (; i < count; i++)
        {
            bool cond = src[i] > threshold;
            if (invert) cond = !cond;
            dst[i] = cond ? maxValue : (byte)0;
        }
    }

    private static unsafe void Threshold16Row(
        ushort* src,
        ushort* dst,
        int count,
        ushort threshold,
        ushort maxValue,
        ThresholdType type)
    {
        // 16bit 版本先走标量，逻辑稳妥，后续若热点明显再继续做更细 SIMD。
        for (int i = 0; i < count; i++)
        {
            ushort s = src[i];
            dst[i] = type switch
            {
                ThresholdType.Binary => s > threshold ? maxValue : (ushort)0,
                ThresholdType.BinaryInv => s > threshold ? (ushort)0 : maxValue,
                ThresholdType.Truncate => s > threshold ? threshold : s,
                ThresholdType.ToZero => s > threshold ? s : (ushort)0,
                ThresholdType.ToZeroInv => s > threshold ? (ushort)0 : s,
                _ => throw new NotSupportedException()
            };
        }
    }
}
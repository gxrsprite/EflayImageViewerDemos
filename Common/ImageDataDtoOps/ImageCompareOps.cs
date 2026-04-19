using System;
using System.Runtime.Intrinsics;
using System.Runtime.Intrinsics.X86;
using System.Runtime.Intrinsics.Arm;

namespace Ruifei.ImageDtoOps;

/// <summary>
/// 图像比较算子。
/// 
/// 将两个同尺寸、同通道、同位深的图像逐元素比较，输出掩码图：
/// - 条件成立 => 最大值
/// - 条件不成立 => 0
/// 
/// 输出：
/// - 8bit  => 255
/// - 16bit => 65535
/// </summary>
public static class ImageCompareOps
{
    /// <summary>
    /// 比较两张图并返回新的掩码图。
    /// </summary>
    public static ImageDataDto Compare(
        ImageDataDto src1,
        ImageDataDto src2,
        CompareType type)
    {
        ImageDataDtoOpsHelper.ValidateSameShape(src1, src2);

        var dst = ImageDataDtoHelper.CreateManagedOutputLike(src1, copyAlpha: true);
        CompareCore(src1, src2, dst, type);
        return dst;
    }

    /// <summary>
    /// 原地比较。
    /// 
    /// 注意：
    /// - srcDst 会被比较结果覆盖，不再保留原始值
    /// - 语义等同于：srcDst = Compare(srcDst, src2)
    /// </summary>
    public static void CompareInplace(
        ImageDataDto srcDst,
        ImageDataDto src2,
        CompareType type)
    {
        ImageDataDtoOpsHelper.ValidateSameShape(srcDst, src2);
        CompareCore(srcDst, src2, srcDst, type);
    }

    private static unsafe void CompareCore(
        ImageDataDto src1,
        ImageDataDto src2,
        ImageDataDto dst,
        CompareType type)
    {
        ImageDataDtoOpsHelper.ValidateSameShape(src1, src2);
        ImageDataDtoOpsHelper.ValidateSameShape(src1, dst);

        int scalarCountPerRow = ImageDataDtoOpsHelper.GetScalarCountPerRow(src1);
        int rowValidBytes = ImageDataDtoOpsHelper.GetRowValidBytes(src1);
        int height = src1.ImageHeight;
        int src1Stride = ImageDataDtoHelper.GetStrideBytesPerRow(src1);
        int src2Stride = ImageDataDtoHelper.GetStrideBytesPerRow(src2);
        int dstStride = ImageDataDtoHelper.GetStrideBytesPerRow(dst);

        if (src1.ImageDepth == 8)
        {
            if (src1.ImageMemoryMode == ImageMemoryMode.Managed &&
                src2.ImageMemoryMode == ImageMemoryMode.Managed &&
                dst.ImageMemoryMode == ImageMemoryMode.Managed)
            {
                fixed (byte* pSrc1 = src1.ImageBytes!)
                fixed (byte* pSrc2 = src2.ImageBytes!)
                fixed (byte* pDst = dst.ImageBytes!)
                {
                    Compare8(pSrc1, src1Stride, pSrc2, src2Stride, pDst, dstStride, scalarCountPerRow, rowValidBytes, height, type);
                }
            }
            else
            {
                byte* pSrc1;
                byte* pSrc2;
                byte* pDst;

                fixed (byte* pSrc1Managed = src1.ImageBytes ?? Array.Empty<byte>())
                fixed (byte* pSrc2Managed = src2.ImageBytes ?? Array.Empty<byte>())
                fixed (byte* pDstManaged = dst.ImageBytes ?? Array.Empty<byte>())
                {
                    pSrc1 = src1.ImageMemoryMode == ImageMemoryMode.Managed ? pSrc1Managed : (byte*)src1.Image.ToPointer();
                    pSrc2 = src2.ImageMemoryMode == ImageMemoryMode.Managed ? pSrc2Managed : (byte*)src2.Image.ToPointer();
                    pDst = dst.ImageMemoryMode == ImageMemoryMode.Managed ? pDstManaged : (byte*)dst.Image.ToPointer();

                    Compare8(pSrc1, src1Stride, pSrc2, src2Stride, pDst, dstStride, scalarCountPerRow, rowValidBytes, height, type);
                }
            }
        }
        else if (src1.ImageDepth == 16)
        {
            if (src1.ImageMemoryMode == ImageMemoryMode.Managed &&
                src2.ImageMemoryMode == ImageMemoryMode.Managed &&
                dst.ImageMemoryMode == ImageMemoryMode.Managed)
            {
                fixed (byte* pSrc1Bytes = src1.ImageBytes!)
                fixed (byte* pSrc2Bytes = src2.ImageBytes!)
                fixed (byte* pDstBytes = dst.ImageBytes!)
                {
                    Compare16((ushort*)pSrc1Bytes, src1Stride, (ushort*)pSrc2Bytes, src2Stride, (ushort*)pDstBytes, dstStride, scalarCountPerRow, rowValidBytes, height, type);
                }
            }
            else
            {
                ushort* pSrc1;
                ushort* pSrc2;
                ushort* pDst;

                fixed (byte* pSrc1Managed = src1.ImageBytes ?? Array.Empty<byte>())
                fixed (byte* pSrc2Managed = src2.ImageBytes ?? Array.Empty<byte>())
                fixed (byte* pDstManaged = dst.ImageBytes ?? Array.Empty<byte>())
                {
                    pSrc1 = src1.ImageMemoryMode == ImageMemoryMode.Managed ? (ushort*)pSrc1Managed : (ushort*)src1.Image.ToPointer();
                    pSrc2 = src2.ImageMemoryMode == ImageMemoryMode.Managed ? (ushort*)pSrc2Managed : (ushort*)src2.Image.ToPointer();
                    pDst = dst.ImageMemoryMode == ImageMemoryMode.Managed ? (ushort*)pDstManaged : (ushort*)dst.Image.ToPointer();

                    Compare16(pSrc1, src1Stride, pSrc2, src2Stride, pDst, dstStride, scalarCountPerRow, rowValidBytes, height, type);
                }
            }
        }
        else
        {
            throw new NotSupportedException("Only ImageDepth 8/16 is supported.");
        }
    }

    private static unsafe void Compare8(
        byte* src1, int src1Stride,
        byte* src2, int src2Stride,
        byte* dst, int dstStride,
        int scalarCountPerRow,
        int rowValidBytes,
        int height,
        CompareType type)
    {
        for (int y = 0; y < height; y++)
        {
            byte* s1 = src1 + y * src1Stride;
            byte* s2 = src2 + y * src2Stride;
            byte* d = dst + y * dstStride;

            Compare8Row(s1, s2, d, scalarCountPerRow, type);
            ImageDataDtoOpsHelper.ZeroPadding(d, rowValidBytes, dstStride);
        }
    }

    private static unsafe void Compare16(
        ushort* src1, int src1StrideBytes,
        ushort* src2, int src2StrideBytes,
        ushort* dst, int dstStrideBytes,
        int scalarCountPerRow,
        int rowValidBytes,
        int height,
        CompareType type)
    {
        int src1Stride = src1StrideBytes / sizeof(ushort);
        int src2Stride = src2StrideBytes / sizeof(ushort);
        int dstStride = dstStrideBytes / sizeof(ushort);

        for (int y = 0; y < height; y++)
        {
            ushort* s1 = src1 + y * src1Stride;
            ushort* s2 = src2 + y * src2Stride;
            ushort* d = dst + y * dstStride;

            Compare16Row(s1, s2, d, scalarCountPerRow, type);
            ImageDataDtoOpsHelper.ZeroPadding((byte*)d, rowValidBytes, dstStrideBytes);
        }
    }

    /// <summary>
    /// 8bit 单行比较。
    /// 
    /// 当前对 Equal / NotEqual 做 SIMD。
    /// 大小比较在不同指令集下无符号 byte 的实现细节更多，
    /// 先走标量，逻辑更稳。
    /// </summary>
    private static unsafe void Compare8Row(
        byte* src1,
        byte* src2,
        byte* dst,
        int count,
        CompareType type)
    {
        if (type == CompareType.Equal || type == CompareType.NotEqual)
        {
            Compare8EqNeRow(src1, src2, dst, count, type == CompareType.NotEqual);
            return;
        }

        for (int i = 0; i < count; i++)
        {
            bool cond = type switch
            {
                CompareType.Greater => src1[i] > src2[i],
                CompareType.GreaterOrEqual => src1[i] >= src2[i],
                CompareType.Less => src1[i] < src2[i],
                CompareType.LessOrEqual => src1[i] <= src2[i],
                _ => throw new NotSupportedException()
            };

            dst[i] = cond ? (byte)255 : (byte)0;
        }
    }

    private static unsafe void Compare8EqNeRow(
        byte* src1,
        byte* src2,
        byte* dst,
        int count,
        bool invert)
    {
        int i = 0;

        if (Avx2.IsSupported)
        {
            Vector256<byte> allOnes = Vector256.Create((byte)0xFF);

            for (; i <= count - 32; i += 32)
            {
                Vector256<byte> a = Avx.LoadVector256(src1 + i);
                Vector256<byte> b = Avx.LoadVector256(src2 + i);
                Vector256<byte> eq = Avx2.CompareEqual(a, b);

                if (invert)
                    eq = Avx2.Xor(eq, allOnes);

                Avx.Store(dst + i, eq);
            }
        }
        else if (Sse2.IsSupported)
        {
            Vector128<byte> allOnes = Vector128.Create((byte)0xFF);

            for (; i <= count - 16; i += 16)
            {
                Vector128<byte> a = Sse2.LoadVector128(src1 + i);
                Vector128<byte> b = Sse2.LoadVector128(src2 + i);
                Vector128<byte> eq = Sse2.CompareEqual(a, b);

                if (invert)
                    eq = Sse2.Xor(eq, allOnes);

                Sse2.Store(dst + i, eq);
            }
        }
        else if (AdvSimd.IsSupported)
        {
            Vector128<byte> allOnes = Vector128.Create((byte)0xFF);

            for (; i <= count - 16; i += 16)
            {
                Vector128<byte> a = AdvSimd.LoadVector128(src1 + i);
                Vector128<byte> b = AdvSimd.LoadVector128(src2 + i);
                Vector128<byte> eq = AdvSimd.CompareEqual(a, b);

                if (invert)
                    eq = AdvSimd.Xor(eq, allOnes);

                AdvSimd.Store(dst + i, eq);
            }
        }

        for (; i < count; i++)
        {
            bool cond = src1[i] == src2[i];
            if (invert) cond = !cond;
            dst[i] = cond ? (byte)255 : (byte)0;
        }
    }

    private static unsafe void Compare16Row(
        ushort* src1,
        ushort* src2,
        ushort* dst,
        int count,
        CompareType type)
    {
        for (int i = 0; i < count; i++)
        {
            bool cond = type switch
            {
                CompareType.Greater => src1[i] > src2[i],
                CompareType.GreaterOrEqual => src1[i] >= src2[i],
                CompareType.Less => src1[i] < src2[i],
                CompareType.LessOrEqual => src1[i] <= src2[i],
                CompareType.Equal => src1[i] == src2[i],
                CompareType.NotEqual => src1[i] != src2[i],
                _ => throw new NotSupportedException()
            };

            dst[i] = cond ? ushort.MaxValue : (ushort)0;
        }
    }
}
using System;
using System.Runtime.Intrinsics;
using System.Runtime.Intrinsics.X86;
using System.Runtime.Intrinsics.Arm;

namespace Ruifei.ImageDtoOps;

/// <summary>
/// 图像与标量的逐元素数学运算算子。
///
/// 当前提供：
/// - AddScalar
/// - SubtractScalar
/// - MultiplyScalar
/// - Clamp
/// - Invert
///
/// 设计说明：
/// 1）所有运算均按“元素”处理，不区分灰度图和彩色图
/// 2）多通道图像会按通道逐元素处理
/// 3）默认返回新的托管 DTO
/// 4）Inplace 版本会直接覆盖原图数据
/// 5）数值超出位深范围时采用饱和裁剪
///    - 8bit: 0 ~ 255
///    - 16bit: 0 ~ 65535
/// </summary>
public static class ImageScalarMathOps
{
    #region Public API

    /// <summary>
    /// 图像逐元素加上一个标量值，返回新的输出 DTO。
    /// 超出范围时会自动裁剪到当前位深允许的范围。
    /// </summary>
    public static ImageDataDto AddScalar(ImageDataDto src, double value)
    {
        ImageDataDtoHelper.Validate(src);

        var dst = ImageDataDtoHelper.CreateOutputLike(src);
        AddScalarCore(src, dst, value);
        return dst;
    }

    /// <summary>
    /// 图像逐元素原地加上一个标量值。
    /// 超出范围时会自动裁剪到当前位深允许的范围。
    /// </summary>
    public static void AddScalarInplace(ImageDataDto src, double value)
    {
        ImageDataDtoHelper.Validate(src);
        AddScalarCore(src, src, value);
    }

    /// <summary>
    /// 图像逐元素减去一个标量值，返回新的输出 DTO。
    /// 超出范围时会自动裁剪到当前位深允许的范围。
    /// </summary>
    public static ImageDataDto SubtractScalar(ImageDataDto src, double value)
    {
        ImageDataDtoHelper.Validate(src);

        var dst = ImageDataDtoHelper.CreateOutputLike(src);
        SubtractScalarCore(src, dst, value);
        return dst;
    }

    /// <summary>
    /// 图像逐元素原地减去一个标量值。
    /// 超出范围时会自动裁剪到当前位深允许的范围。
    /// </summary>
    public static void SubtractScalarInplace(ImageDataDto src, double value)
    {
        ImageDataDtoHelper.Validate(src);
        SubtractScalarCore(src, src, value);
    }

    /// <summary>
    /// 图像逐元素乘以一个标量值，返回新的输出 DTO。
    /// 结果采用四舍五入后再做饱和裁剪。
    /// </summary>
    public static ImageDataDto MultiplyScalar(ImageDataDto src, double value)
    {
        ImageDataDtoHelper.Validate(src);

        var dst = ImageDataDtoHelper.CreateOutputLike(src);
        MultiplyScalarCore(src, dst, value);
        return dst;
    }

    /// <summary>
    /// 图像逐元素原地乘以一个标量值。
    /// 结果采用四舍五入后再做饱和裁剪。
    /// </summary>
    public static void MultiplyScalarInplace(ImageDataDto src, double value)
    {
        ImageDataDtoHelper.Validate(src);
        MultiplyScalarCore(src, src, value);
    }

    /// <summary>
    /// 将图像逐元素限制到指定范围 [minValue, maxValue] 内，返回新的输出 DTO。
    /// 
    /// 注意：
    /// - minValue 和 maxValue 先按当前位深裁剪
    /// - 若 minValue > maxValue，则抛异常
    /// </summary>
    public static ImageDataDto Clamp(ImageDataDto src, double minValue, double maxValue)
    {
        ImageDataDtoHelper.Validate(src);

        var dst = ImageDataDtoHelper.CreateOutputLike(src);
        ClampCore(src, dst, minValue, maxValue);
        return dst;
    }

    /// <summary>
    /// 将图像逐元素原地限制到指定范围 [minValue, maxValue] 内。
    /// 
    /// 注意：
    /// - minValue 和 maxValue 先按当前位深裁剪
    /// - 若 minValue > maxValue，则抛异常
    /// </summary>
    public static void ClampInplace(ImageDataDto src, double minValue, double maxValue)
    {
        ImageDataDtoHelper.Validate(src);
        ClampCore(src, src, minValue, maxValue);
    }

    /// <summary>
    /// 对图像做反相，返回新的输出 DTO。
    /// 
    /// 规则：
    /// - 8bit  : dst = 255 - src
    /// - 16bit : dst = 65535 - src
    /// </summary>
    public static ImageDataDto Invert(ImageDataDto src)
    {
        ImageDataDtoHelper.Validate(src);

        var dst = ImageDataDtoHelper.CreateOutputLike(src);
        InvertCore(src, dst);
        return dst;
    }

    /// <summary>
    /// 对图像做原地反相。
    /// 
    /// 规则：
    /// - 8bit  : dst = 255 - src
    /// - 16bit : dst = 65535 - src
    /// </summary>
    public static void InvertInplace(ImageDataDto src)
    {
        ImageDataDtoHelper.Validate(src);
        InvertCore(src, src);
    }

    #endregion

    #region Core dispatch

    private static unsafe void AddScalarCore(ImageDataDto src, ImageDataDto dst, double value)
    {
        ImageDataDtoOpsHelper.ValidateSameShape(src, dst);

        if (src.ImageDepth == 8)
            DispatchUnary8(src, dst, (s, d, c) => AddScalar8Row(s, d, c, value));
        else if (src.ImageDepth == 16)
            DispatchUnary16(src, dst, (s, d, c) => AddScalar16Row(s, d, c, value));
        else
            throw new NotSupportedException("Only ImageDepth 8/16 is supported.");
    }

    private static unsafe void SubtractScalarCore(ImageDataDto src, ImageDataDto dst, double value)
    {
        ImageDataDtoOpsHelper.ValidateSameShape(src, dst);

        if (src.ImageDepth == 8)
            DispatchUnary8(src, dst, (s, d, c) => SubtractScalar8Row(s, d, c, value));
        else if (src.ImageDepth == 16)
            DispatchUnary16(src, dst, (s, d, c) => SubtractScalar16Row(s, d, c, value));
        else
            throw new NotSupportedException("Only ImageDepth 8/16 is supported.");
    }

    private static unsafe void MultiplyScalarCore(ImageDataDto src, ImageDataDto dst, double value)
    {
        ImageDataDtoOpsHelper.ValidateSameShape(src, dst);

        if (src.ImageDepth == 8)
            DispatchUnary8(src, dst, (s, d, c) => MultiplyScalar8Row(s, d, c, value));
        else if (src.ImageDepth == 16)
            DispatchUnary16(src, dst, (s, d, c) => MultiplyScalar16Row(s, d, c, value));
        else
            throw new NotSupportedException("Only ImageDepth 8/16 is supported.");
    }

    private static unsafe void ClampCore(ImageDataDto src, ImageDataDto dst, double minValue, double maxValue)
    {
        ImageDataDtoOpsHelper.ValidateSameShape(src, dst);

        if (src.ImageDepth == 8)
        {
            byte min = ClampToByte(minValue);
            byte max = ClampToByte(maxValue);
            if (min > max) throw new ArgumentException("minValue cannot be greater than maxValue.");

            DispatchUnary8(src, dst, (s, d, c) => Clamp8Row(s, d, c, min, max));
        }
        else if (src.ImageDepth == 16)
        {
            ushort min = ClampToUShort(minValue);
            ushort max = ClampToUShort(maxValue);
            if (min > max) throw new ArgumentException("minValue cannot be greater than maxValue.");

            DispatchUnary16(src, dst, (s, d, c) => Clamp16Row(s, d, c, min, max));
        }
        else
        {
            throw new NotSupportedException("Only ImageDepth 8/16 is supported.");
        }
    }

    private static unsafe void InvertCore(ImageDataDto src, ImageDataDto dst)
    {
        ImageDataDtoOpsHelper.ValidateSameShape(src, dst);

        if (src.ImageDepth == 8)
            DispatchUnary8(src, dst, Invert8Row);
        else if (src.ImageDepth == 16)
            DispatchUnary16(src, dst, Invert16Row);
        else
            throw new NotSupportedException("Only ImageDepth 8/16 is supported.");
    }

    #endregion

    #region Dispatch

    /// <summary>
    /// 8bit 单输入算子分发。
    /// 
    /// 负责：
    /// - 取 stride / 行元素数 / 行有效字节数
    /// - 托管 / 非托管指针展开
    /// - 逐行调用具体 row 算法
    /// - 清零输出 padding 区域
    /// </summary>
    private static unsafe void DispatchUnary8(ImageDataDto src, ImageDataDto dst, UnaryOp8 rowOp)
    {
        int scalarCountPerRow = ImageDataDtoOpsHelper.GetScalarCountPerRow(src);
        int rowValidBytes = ImageDataDtoOpsHelper.GetRowValidBytes(src);
        int height = src.ImageHeight;
        int srcStride = ImageDataDtoHelper.GetStrideBytesPerRow(src);
        int dstStride = ImageDataDtoHelper.GetStrideBytesPerRow(dst);

        if (src.ImageMemoryMode == ImageMemoryMode.Managed &&
            dst.ImageMemoryMode == ImageMemoryMode.Managed)
        {
            fixed (byte* pSrc = src.ImageBytes!)
            fixed (byte* pDst = dst.ImageBytes!)
            {
                for (int y = 0; y < height; y++)
                {
                    byte* s = pSrc + y * srcStride;
                    byte* d = pDst + y * dstStride;

                    rowOp(s, d, scalarCountPerRow);
                    ImageDataDtoOpsHelper.ZeroPadding(d, rowValidBytes, dstStride);
                }
            }
        }
        else
        {
            fixed (byte* pSrcManaged = src.ImageBytes ?? Array.Empty<byte>())
            fixed (byte* pDstManaged = dst.ImageBytes ?? Array.Empty<byte>())
            {
                byte* pSrc = src.ImageMemoryMode == ImageMemoryMode.Managed ? pSrcManaged : (byte*)src.Image.ToPointer();
                byte* pDst = dst.ImageMemoryMode == ImageMemoryMode.Managed ? pDstManaged : (byte*)dst.Image.ToPointer();

                for (int y = 0; y < height; y++)
                {
                    byte* s = pSrc + y * srcStride;
                    byte* d = pDst + y * dstStride;

                    rowOp(s, d, scalarCountPerRow);
                    ImageDataDtoOpsHelper.ZeroPadding(d, rowValidBytes, dstStride);
                }
            }
        }
    }

    /// <summary>
    /// 16bit 单输入算子分发。
    /// 
    /// 注意：
    /// - stride 传入时单位是字节
    /// - 行处理前会换算为 ushort 元素步长
    /// </summary>
    private static unsafe void DispatchUnary16(ImageDataDto src, ImageDataDto dst, UnaryOp16 rowOp)
    {
        int scalarCountPerRow = ImageDataDtoOpsHelper.GetScalarCountPerRow(src);
        int rowValidBytes = ImageDataDtoOpsHelper.GetRowValidBytes(src);
        int height = src.ImageHeight;
        int srcStrideBytes = ImageDataDtoHelper.GetStrideBytesPerRow(src);
        int dstStrideBytes = ImageDataDtoHelper.GetStrideBytesPerRow(dst);

        int srcStride = srcStrideBytes / sizeof(ushort);
        int dstStride = dstStrideBytes / sizeof(ushort);

        if (src.ImageMemoryMode == ImageMemoryMode.Managed &&
            dst.ImageMemoryMode == ImageMemoryMode.Managed)
        {
            fixed (byte* pSrcBytes = src.ImageBytes!)
            fixed (byte* pDstBytes = dst.ImageBytes!)
            {
                ushort* pSrc = (ushort*)pSrcBytes;
                ushort* pDst = (ushort*)pDstBytes;

                for (int y = 0; y < height; y++)
                {
                    ushort* s = pSrc + y * srcStride;
                    ushort* d = pDst + y * dstStride;

                    rowOp(s, d, scalarCountPerRow);
                    ImageDataDtoOpsHelper.ZeroPadding((byte*)d, rowValidBytes, dstStrideBytes);
                }
            }
        }
        else
        {
            fixed (byte* pSrcManaged = src.ImageBytes ?? Array.Empty<byte>())
            fixed (byte* pDstManaged = dst.ImageBytes ?? Array.Empty<byte>())
            {
                ushort* pSrc = src.ImageMemoryMode == ImageMemoryMode.Managed ? (ushort*)pSrcManaged : (ushort*)src.Image.ToPointer();
                ushort* pDst = dst.ImageMemoryMode == ImageMemoryMode.Managed ? (ushort*)pDstManaged : (ushort*)dst.Image.ToPointer();

                for (int y = 0; y < height; y++)
                {
                    ushort* s = pSrc + y * srcStride;
                    ushort* d = pDst + y * dstStride;

                    rowOp(s, d, scalarCountPerRow);
                    ImageDataDtoOpsHelper.ZeroPadding((byte*)d, rowValidBytes, dstStrideBytes);
                }
            }
        }
    }

    #endregion

    #region Row ops - 8bit

    /// <summary>
    /// 8bit 加标量。
    /// 
    /// 优化策略：
    /// - 当 value 为 [0,255] 内整数时，可使用硬件饱和加法 SIMD
    /// - 否则回落到标量实现
    /// </summary>
    private static unsafe void AddScalar8Row(byte* src, byte* dst, int count, double value)
    {

        int i = 0;
        if (!IsInteger(value) || value < 0 || value > 255)
        {
            for (i = 0; i < count; i++)
            {
                dst[i] = ClampToByte(src[i] + value);
            }
            return;
        }

        byte scalar = (byte)value;

        if (scalar == 0)
        {
            Copy8(src, dst, count);
            return;
        }

        if (Avx2.IsSupported)
        {
            Vector256<byte> vScalar = Vector256.Create(scalar);

            for (; i <= count - 32; i += 32)
            {
                Vector256<byte> a = Avx.LoadVector256(src + i);
                Vector256<byte> r = Avx2.AddSaturate(a, vScalar);
                Avx.Store(dst + i, r);
            }
        }
        else if (Sse2.IsSupported)
        {
            Vector128<byte> vScalar = Vector128.Create(scalar);

            for (; i <= count - 16; i += 16)
            {
                Vector128<byte> a = Sse2.LoadVector128(src + i);
                Vector128<byte> r = Sse2.AddSaturate(a, vScalar);
                Sse2.Store(dst + i, r);
            }
        }
        else if (AdvSimd.IsSupported)
        {
            Vector128<byte> vScalar = Vector128.Create(scalar);

            for (; i <= count - 16; i += 16)
            {
                Vector128<byte> a = AdvSimd.LoadVector128(src + i);
                Vector128<byte> r = AdvSimd.AddSaturate(a, vScalar);
                AdvSimd.Store(dst + i, r);
            }
        }

        for (; i < count; i++)
        {
            int sum = src[i] + scalar;
            dst[i] = sum > 255 ? (byte)255 : (byte)sum;
        }
    }

    /// <summary>
    /// 8bit 减标量。
    /// 
    /// 优化策略：
    /// - 当 value 为 [0,255] 内整数时，可使用硬件饱和减法 SIMD
    /// - 否则回落到标量实现
    /// </summary>
    private static unsafe void SubtractScalar8Row(byte* src, byte* dst, int count, double value)
    {
        int i = 0;
        if (!IsInteger(value) || value < 0 || value > 255)
        {
            for (i = 0; i < count; i++)
            {
                dst[i] = ClampToByte(src[i] - value);
            }
            return;
        }

        byte scalar = (byte)value;

        if (scalar == 0)
        {
            Copy8(src, dst, count);
            return;
        }

        if (Avx2.IsSupported)
        {
            Vector256<byte> vScalar = Vector256.Create(scalar);

            for (; i <= count - 32; i += 32)
            {
                Vector256<byte> a = Avx.LoadVector256(src + i);
                Vector256<byte> r = Avx2.SubtractSaturate(a, vScalar);
                Avx.Store(dst + i, r);
            }
        }
        else if (Sse2.IsSupported)
        {
            Vector128<byte> vScalar = Vector128.Create(scalar);

            for (; i <= count - 16; i += 16)
            {
                Vector128<byte> a = Sse2.LoadVector128(src + i);
                Vector128<byte> r = Sse2.SubtractSaturate(a, vScalar);
                Sse2.Store(dst + i, r);
            }
        }
        else if (AdvSimd.IsSupported)
        {
            Vector128<byte> vScalar = Vector128.Create(scalar);

            for (; i <= count - 16; i += 16)
            {
                Vector128<byte> a = AdvSimd.LoadVector128(src + i);
                Vector128<byte> r = AdvSimd.SubtractSaturate(a, vScalar);
                AdvSimd.Store(dst + i, r);
            }
        }

        for (; i < count; i++)
        {
            int diff = src[i] - scalar;
            dst[i] = diff < 0 ? (byte)0 : (byte)diff;
        }
    }

    /// <summary>
    /// 8bit 乘标量。
    /// 
    /// 这里优先保证正确性。
    /// 对于 double 乘法，跨 ISA 做纯 byte 路径 SIMD 会比较麻烦，
    /// 因此当前统一采用标量实现，后续如果热点明显再继续做分支优化。
    /// </summary>
    private static unsafe void MultiplyScalar8Row(byte* src, byte* dst, int count, double value)
    {
        for (int i = 0; i < count; i++)
        {
            double v = Math.Round(src[i] * value, MidpointRounding.AwayFromZero);
            dst[i] = ClampToByte(v);
        }
    }

    /// <summary>
    /// 8bit Clamp。
    /// </summary>
    private static unsafe void Clamp8Row(byte* src, byte* dst, int count, byte min, byte max)
    {
        int i = 0;

        if (Avx2.IsSupported)
        {
            Vector256<byte> vMin = Vector256.Create(min);
            Vector256<byte> vMax = Vector256.Create(max);

            for (; i <= count - 32; i += 32)
            {
                Vector256<byte> a = Avx.LoadVector256(src + i);
                Vector256<byte> clamped = Avx2.Min(Avx2.Max(a, vMin), vMax);
                Avx.Store(dst + i, clamped);
            }
        }
        else if (Sse2.IsSupported)
        {
            Vector128<byte> vMin = Vector128.Create(min);
            Vector128<byte> vMax = Vector128.Create(max);

            for (; i <= count - 16; i += 16)
            {
                Vector128<byte> a = Sse2.LoadVector128(src + i);
                Vector128<byte> clamped = Sse2.Min(Sse2.Max(a, vMin), vMax);
                Sse2.Store(dst + i, clamped);
            }
        }
        else if (AdvSimd.IsSupported)
        {
            Vector128<byte> vMin = Vector128.Create(min);
            Vector128<byte> vMax = Vector128.Create(max);

            for (; i <= count - 16; i += 16)
            {
                Vector128<byte> a = AdvSimd.LoadVector128(src + i);
                Vector128<byte> clamped = AdvSimd.Min(AdvSimd.Max(a, vMin), vMax);
                AdvSimd.Store(dst + i, clamped);
            }
        }

        for (; i < count; i++)
        {
            byte v = src[i];
            if (v < min) v = min;
            if (v > max) v = max;
            dst[i] = v;
        }
    }

    /// <summary>
    /// 8bit 反相。
    /// 
    /// 规则：
    /// dst = 255 - src
    /// 
    /// 实现技巧：
    /// 对 byte 而言，255 - x 等价于按位取反 ~x。
    /// </summary>
    private static unsafe void Invert8Row(byte* src, byte* dst, int count)
    {
        int i = 0;

        if (Avx2.IsSupported)
        {
            Vector256<byte> allOnes = Vector256.Create((byte)0xFF);

            for (; i <= count - 32; i += 32)
            {
                Vector256<byte> a = Avx.LoadVector256(src + i);
                Vector256<byte> r = Avx2.Xor(a, allOnes);
                Avx.Store(dst + i, r);
            }
        }
        else if (Sse2.IsSupported)
        {
            Vector128<byte> allOnes = Vector128.Create((byte)0xFF);

            for (; i <= count - 16; i += 16)
            {
                Vector128<byte> a = Sse2.LoadVector128(src + i);
                Vector128<byte> r = Sse2.Xor(a, allOnes);
                Sse2.Store(dst + i, r);
            }
        }
        else if (AdvSimd.IsSupported)
        {
            Vector128<byte> allOnes = Vector128.Create((byte)0xFF);

            for (; i <= count - 16; i += 16)
            {
                Vector128<byte> a = AdvSimd.LoadVector128(src + i);
                Vector128<byte> r = AdvSimd.Xor(a, allOnes);
                AdvSimd.Store(dst + i, r);
            }
        }

        for (; i < count; i++)
        {
            dst[i] = (byte)~src[i];
        }
    }

    #endregion

    #region Row ops - 16bit

    /// <summary>
    /// 16bit 加标量。
    /// 当前优先采用标量实现，保证正确性。
    /// </summary>
    private static unsafe void AddScalar16Row(ushort* src, ushort* dst, int count, double value)
    {
        for (int i = 0; i < count; i++)
        {
            dst[i] = ClampToUShort(src[i] + value);
        }
    }

    /// <summary>
    /// 16bit 减标量。
    /// 当前优先采用标量实现，保证正确性。
    /// </summary>
    private static unsafe void SubtractScalar16Row(ushort* src, ushort* dst, int count, double value)
    {
        for (int i = 0; i < count; i++)
        {
            dst[i] = ClampToUShort(src[i] - value);
        }
    }

    /// <summary>
    /// 16bit 乘标量。
    /// 结果采用四舍五入后再做饱和裁剪。
    /// </summary>
    private static unsafe void MultiplyScalar16Row(ushort* src, ushort* dst, int count, double value)
    {
        for (int i = 0; i < count; i++)
        {
            double v = Math.Round(src[i] * value, MidpointRounding.AwayFromZero);
            dst[i] = ClampToUShort(v);
        }
    }

    /// <summary>
    /// 16bit Clamp。
    /// </summary>
    private static unsafe void Clamp16Row(ushort* src, ushort* dst, int count, ushort min, ushort max)
    {
        for (int i = 0; i < count; i++)
        {
            ushort v = src[i];
            if (v < min) v = min;
            if (v > max) v = max;
            dst[i] = v;
        }
    }

    /// <summary>
    /// 16bit 反相。
    /// 
    /// 规则：
    /// dst = 65535 - src
    /// 
    /// 对 ushort 而言，这同样等价于按位取反。
    /// </summary>
    private static unsafe void Invert16Row(ushort* src, ushort* dst, int count)
    {
        for (int i = 0; i < count; i++)
        {
            dst[i] = (ushort)~src[i];
        }
    }

    #endregion

    #region Unsafe delegates

    /// <summary>
    /// 8bit 单输入单行算子委托。
    /// </summary>
    private unsafe delegate void UnaryOp8(byte* src, byte* dst, int count);

    /// <summary>
    /// 16bit 单输入单行算子委托。
    /// </summary>
    private unsafe delegate void UnaryOp16(ushort* src, ushort* dst, int count);

    #endregion

    #region Helper

    /// <summary>
    /// 判断 double 是否是整数值。
    /// </summary>
    private static bool IsInteger(double value)
    {
        return Math.Abs(value - Math.Round(value)) < double.Epsilon;
    }

    /// <summary>
    /// 将 double 裁剪到 byte 范围，并采用四舍五入。
    /// </summary>
    private static byte ClampToByte(double value)
    {
        double rounded = Math.Round(value, MidpointRounding.AwayFromZero);

        if (rounded <= byte.MinValue) return byte.MinValue;
        if (rounded >= byte.MaxValue) return byte.MaxValue;
        return (byte)rounded;
    }

    /// <summary>
    /// 将 double 裁剪到 ushort 范围，并采用四舍五入。
    /// </summary>
    private static ushort ClampToUShort(double value)
    {
        double rounded = Math.Round(value, MidpointRounding.AwayFromZero);

        if (rounded <= ushort.MinValue) return ushort.MinValue;
        if (rounded >= ushort.MaxValue) return ushort.MaxValue;
        return (ushort)rounded;
    }

    /// <summary>
    /// 8bit 快速拷贝。
    /// 用于某些标量为 0 的场景，避免进入额外运算。
    /// </summary>
    private static unsafe void Copy8(byte* src, byte* dst, int count)
    {
        Buffer.MemoryCopy(src, dst, count, count);
    }

    #endregion
}
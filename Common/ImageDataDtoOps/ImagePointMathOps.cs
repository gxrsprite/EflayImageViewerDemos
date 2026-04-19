using System;

namespace Ruifei.ImageDtoOps;

/// <summary>
/// 逐像素点运算算子。
/// 用于 ImageJ 风格的 Process -> Math 单图变换。
/// </summary>
public static class ImagePointMathOps
{
    public static ImageDataDto DivideScalar(ImageDataDto src, double value, MemoryConvertType convertType = MemoryConvertType.AsSame)
    {
        if (Math.Abs(value) < double.Epsilon)
            throw new DivideByZeroException("Divide value cannot be zero.");

        if (convertType == MemoryConvertType.AsSame)
            return ImageScalarMathOps.MultiplyScalar(src, 1.0 / value);

        using ImageDataDto converted = ImageDataDtoHelper.Clone(src, convertType);
        return ImageScalarMathOps.MultiplyScalar(converted, 1.0 / value);
    }

    public static void DivideScalarInplace(ImageDataDto src, double value)
    {
        if (Math.Abs(value) < double.Epsilon)
            throw new DivideByZeroException("Divide value cannot be zero.");

        ImageScalarMathOps.MultiplyScalarInplace(src, 1.0 / value);
    }

    public static ImageDataDto Log(ImageDataDto src, MemoryConvertType convertType = MemoryConvertType.AsSame)
    {
        ImageDataDtoHelper.Validate(src);

        ImageDataDto dst = ImageDataDtoHelper.CreateOutputLike(src, convertType);
        TransformCore(src, dst, static (normalized, _) => Math.Log(1.0 + normalized), 1.0);
        return dst;
    }

    public static void LogInplace(ImageDataDto src)
    {
        ImageDataDtoHelper.Validate(src);
        TransformCore(src, src, static (normalized, _) => Math.Log(1.0 + normalized), 1.0);
    }

    public static ImageDataDto Exp(ImageDataDto src, MemoryConvertType convertType = MemoryConvertType.AsSame)
    {
        ImageDataDtoHelper.Validate(src);

        ImageDataDto dst = ImageDataDtoHelper.CreateOutputLike(src, convertType);
        double expDenominator = Math.E - 1.0;
        TransformCore(src, dst, static (normalized, state) => (Math.Exp(normalized) - 1.0) / state, expDenominator);
        return dst;
    }

    public static void ExpInplace(ImageDataDto src)
    {
        ImageDataDtoHelper.Validate(src);
        double expDenominator = Math.E - 1.0;
        TransformCore(src, src, static (normalized, state) => (Math.Exp(normalized) - 1.0) / state, expDenominator);
    }

    public static ImageDataDto Gamma(ImageDataDto src, double gamma, MemoryConvertType convertType = MemoryConvertType.AsSame)
    {
        ImageDataDtoHelper.Validate(src);
        ValidateGamma(gamma);

        ImageDataDto dst = ImageDataDtoHelper.CreateOutputLike(src, convertType);
        TransformCore(src, dst, static (normalized, state) => Math.Pow(normalized, state), gamma);
        return dst;
    }

    public static void GammaInplace(ImageDataDto src, double gamma)
    {
        ImageDataDtoHelper.Validate(src);
        ValidateGamma(gamma);
        TransformCore(src, src, static (normalized, state) => Math.Pow(normalized, state), gamma);
    }

    private static unsafe void TransformCore(
        ImageDataDto src,
        ImageDataDto dst,
        Func<double, double, double> transform,
        double state)
    {
        ImageDataDtoOpsHelper.ValidateSameShape(src, dst);

        int scalarCountPerRow = ImageDataDtoOpsHelper.GetScalarCountPerRow(src);
        int rowValidBytes = ImageDataDtoOpsHelper.GetRowValidBytes(src);
        int height = src.ImageHeight;
        int srcStrideBytes = ImageDataDtoHelper.GetStrideBytesPerRow(src);
        int dstStrideBytes = ImageDataDtoHelper.GetStrideBytesPerRow(dst);
        double maxValue = GetMaxValue(src);

        if (src.ImageDepth == 8)
        {
            Dispatch8(src, dst, scalarCountPerRow, rowValidBytes, height, srcStrideBytes, dstStrideBytes, maxValue, transform, state);
            return;
        }

        if (src.ImageDepth == 16)
        {
            Dispatch16(src, dst, scalarCountPerRow, rowValidBytes, height, srcStrideBytes, dstStrideBytes, maxValue, transform, state);
            return;
        }

        throw new NotSupportedException("Only ImageDepth 8/16 is supported.");
    }

    private static unsafe void Dispatch8(
        ImageDataDto src,
        ImageDataDto dst,
        int scalarCountPerRow,
        int rowValidBytes,
        int height,
        int srcStrideBytes,
        int dstStrideBytes,
        double maxValue,
        Func<double, double, double> transform,
        double state)
    {
        fixed (byte* pSrcManaged = src.ImageBytes ?? Array.Empty<byte>())
        fixed (byte* pDstManaged = dst.ImageBytes ?? Array.Empty<byte>())
        {
            byte* pSrc = src.ImageMemoryMode == ImageMemoryMode.Managed ? pSrcManaged : (byte*)src.Image.ToPointer();
            byte* pDst = dst.ImageMemoryMode == ImageMemoryMode.Managed ? pDstManaged : (byte*)dst.Image.ToPointer();

            for (int y = 0; y < height; y++)
            {
                byte* srcRow = pSrc + y * srcStrideBytes;
                byte* dstRow = pDst + y * dstStrideBytes;

                for (int i = 0; i < scalarCountPerRow; i++)
                {
                    double normalized = srcRow[i] / maxValue;
                    double transformed = transform(normalized, state);
                    dstRow[i] = ClampToByte(transformed * maxValue);
                }

                ImageDataDtoOpsHelper.ZeroPadding(dstRow, rowValidBytes, dstStrideBytes);
            }
        }
    }

    private static unsafe void Dispatch16(
        ImageDataDto src,
        ImageDataDto dst,
        int scalarCountPerRow,
        int rowValidBytes,
        int height,
        int srcStrideBytes,
        int dstStrideBytes,
        double maxValue,
        Func<double, double, double> transform,
        double state)
    {
        int srcStride = srcStrideBytes / sizeof(ushort);
        int dstStride = dstStrideBytes / sizeof(ushort);

        fixed (byte* pSrcManagedBytes = src.ImageBytes ?? Array.Empty<byte>())
        fixed (byte* pDstManagedBytes = dst.ImageBytes ?? Array.Empty<byte>())
        {
            ushort* pSrc = src.ImageMemoryMode == ImageMemoryMode.Managed ? (ushort*)pSrcManagedBytes : (ushort*)src.Image.ToPointer();
            ushort* pDst = dst.ImageMemoryMode == ImageMemoryMode.Managed ? (ushort*)pDstManagedBytes : (ushort*)dst.Image.ToPointer();

            for (int y = 0; y < height; y++)
            {
                ushort* srcRow = pSrc + y * srcStride;
                ushort* dstRow = pDst + y * dstStride;

                for (int i = 0; i < scalarCountPerRow; i++)
                {
                    double normalized = srcRow[i] / maxValue;
                    double transformed = transform(normalized, state);
                    dstRow[i] = ClampToUShort(transformed * maxValue);
                }

                ImageDataDtoOpsHelper.ZeroPadding((byte*)dstRow, rowValidBytes, dstStrideBytes);
            }
        }
    }

    private static void ValidateGamma(double gamma)
    {
        if (double.IsNaN(gamma) || double.IsInfinity(gamma) || gamma <= 0)
            throw new ArgumentOutOfRangeException(nameof(gamma), "Gamma must be greater than zero.");
    }

    private static double GetMaxValue(ImageDataDto src)
    {
        if (src.RealDepth is >= 1 and <= 16)
            return (1 << src.RealDepth) - 1;

        return src.ImageDepth == 16 ? ushort.MaxValue : byte.MaxValue;
    }

    private static byte ClampToByte(double value)
    {
        double rounded = Math.Round(value, MidpointRounding.AwayFromZero);
        if (rounded <= byte.MinValue) return byte.MinValue;
        if (rounded >= byte.MaxValue) return byte.MaxValue;
        return (byte)rounded;
    }

    private static ushort ClampToUShort(double value)
    {
        double rounded = Math.Round(value, MidpointRounding.AwayFromZero);
        if (rounded <= ushort.MinValue) return ushort.MinValue;
        if (rounded >= ushort.MaxValue) return ushort.MaxValue;
        return (ushort)rounded;
    }
}

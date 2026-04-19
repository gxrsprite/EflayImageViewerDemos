using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Runtime.Intrinsics;
using System.Runtime.Intrinsics.X86;

public readonly struct MinMaxResult
{
    public int Min { get; }
    public int Max { get; }

    public bool IsFlat => Min == Max;
    public int Range => Max - Min;

    public MinMaxResult(int min, int max)
    {
        Min = min;
        Max = max;
    }

    public override string ToString() => $"Min={Min}, Max={Max}";
}

public readonly struct MinMaxLocResult
{
    public int Min { get; }
    public int Max { get; }
    public int MinX { get; }
    public int MinY { get; }
    public int MaxX { get; }
    public int MaxY { get; }

    public MinMaxLocResult(int min, int max, int minX, int minY, int maxX, int maxY)
    {
        Min = min;
        Max = max;
        MinX = minX;
        MinY = minY;
        MaxX = maxX;
        MaxY = maxY;
    }

    public override string ToString() => $"Min={Min} at ({MinX},{MinY}), Max={Max} at ({MaxX},{MaxY})";
}
public static unsafe class ImageStatisticsHelper
{
    #region FindMinMax

    public static MinMaxResult FindMinMax(
            IntPtr source,
            int imageWidth,
            int imageHeight,
            int pixelSize,
            int strideBytesPerRow)
    {
        return FindMinMax(source.ToPointer(), imageWidth, imageHeight, pixelSize, strideBytesPerRow);
    }
    public static MinMaxResult FindMinMax(
            void* source,
            int imageWidth,
            int imageHeight,
            int pixelSize,
            int strideBytesPerRow)
    {
        if (source == null)
            throw new ArgumentNullException(nameof(source));

        if (imageWidth <= 0)
            throw new ArgumentOutOfRangeException(nameof(imageWidth));

        if (imageHeight <= 0)
            throw new ArgumentOutOfRangeException(nameof(imageHeight));

        if (pixelSize != 1 && pixelSize != 2)
            throw new NotSupportedException($"Unsupported pixelSize: {pixelSize}. Only 1 and 2 are supported.");

        int minStride = checked(imageWidth * pixelSize);
        if (strideBytesPerRow < minStride)
            throw new ArgumentException(
                $"strideBytesPerRow ({strideBytesPerRow}) is smaller than width * pixelSize ({minStride}).",
                nameof(strideBytesPerRow));

        return pixelSize switch
        {
            1 => Avx2.IsSupported
                ? FindMinMax8Avx2((byte*)source, imageWidth, imageHeight, strideBytesPerRow)
                : FindMinMax8Scalar((byte*)source, imageWidth, imageHeight, strideBytesPerRow),

            2 => Avx2.IsSupported
                ? FindMinMax16Avx2((byte*)source, imageWidth, imageHeight, strideBytesPerRow)
                : FindMinMax16Scalar((byte*)source, imageWidth, imageHeight, strideBytesPerRow),

            _ => throw new NotSupportedException($"Unsupported pixelSize: {pixelSize}")
        };
    }

    #region 8-bit Scalar

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static MinMaxResult FindMinMax8Scalar(
        byte* source,
        int width,
        int height,
        int strideBytesPerRow)
    {
        byte globalMin = byte.MaxValue;
        byte globalMax = byte.MinValue;

        for (int y = 0; y < height; y++)
        {
            byte* row = source + (nint)y * strideBytesPerRow;

            int x = 0;

            // 简单展开，减少分支和索引开销
            for (; x <= width - 8; x += 8)
            {
                byte v0 = row[x + 0];
                byte v1 = row[x + 1];
                byte v2 = row[x + 2];
                byte v3 = row[x + 3];
                byte v4 = row[x + 4];
                byte v5 = row[x + 5];
                byte v6 = row[x + 6];
                byte v7 = row[x + 7];

                if (v0 < globalMin) globalMin = v0; if (v0 > globalMax) globalMax = v0;
                if (v1 < globalMin) globalMin = v1; if (v1 > globalMax) globalMax = v1;
                if (v2 < globalMin) globalMin = v2; if (v2 > globalMax) globalMax = v2;
                if (v3 < globalMin) globalMin = v3; if (v3 > globalMax) globalMax = v3;
                if (v4 < globalMin) globalMin = v4; if (v4 > globalMax) globalMax = v4;
                if (v5 < globalMin) globalMin = v5; if (v5 > globalMax) globalMax = v5;
                if (v6 < globalMin) globalMin = v6; if (v6 > globalMax) globalMax = v6;
                if (v7 < globalMin) globalMin = v7; if (v7 > globalMax) globalMax = v7;
            }

            for (; x < width; x++)
            {
                byte v = row[x];
                if (v < globalMin) globalMin = v;
                if (v > globalMax) globalMax = v;
            }
        }

        return new MinMaxResult(globalMin, globalMax);
    }

    #endregion

    #region 16-bit Scalar

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static MinMaxResult FindMinMax16Scalar(
        byte* source,
        int width,
        int height,
        int strideBytesPerRow)
    {
        ushort globalMin = ushort.MaxValue;
        ushort globalMax = ushort.MinValue;

        for (int y = 0; y < height; y++)
        {
            ushort* row = (ushort*)(source + (nint)y * strideBytesPerRow);

            int x = 0;

            for (; x <= width - 8; x += 8)
            {
                ushort v0 = row[x + 0];
                ushort v1 = row[x + 1];
                ushort v2 = row[x + 2];
                ushort v3 = row[x + 3];
                ushort v4 = row[x + 4];
                ushort v5 = row[x + 5];
                ushort v6 = row[x + 6];
                ushort v7 = row[x + 7];

                if (v0 < globalMin) globalMin = v0; if (v0 > globalMax) globalMax = v0;
                if (v1 < globalMin) globalMin = v1; if (v1 > globalMax) globalMax = v1;
                if (v2 < globalMin) globalMin = v2; if (v2 > globalMax) globalMax = v2;
                if (v3 < globalMin) globalMin = v3; if (v3 > globalMax) globalMax = v3;
                if (v4 < globalMin) globalMin = v4; if (v4 > globalMax) globalMax = v4;
                if (v5 < globalMin) globalMin = v5; if (v5 > globalMax) globalMax = v5;
                if (v6 < globalMin) globalMin = v6; if (v6 > globalMax) globalMax = v6;
                if (v7 < globalMin) globalMin = v7; if (v7 > globalMax) globalMax = v7;
            }

            for (; x < width; x++)
            {
                ushort v = row[x];
                if (v < globalMin) globalMin = v;
                if (v > globalMax) globalMax = v;
            }
        }

        return new MinMaxResult(globalMin, globalMax);
    }

    #endregion

    #region 8-bit AVX2

    private static MinMaxResult FindMinMax8Avx2(
        byte* source,
        int width,
        int height,
        int strideBytesPerRow)
    {
        byte globalMin = byte.MaxValue;
        byte globalMax = byte.MinValue;

        Vector256<byte> allMin = Vector256.Create(byte.MaxValue);
        Vector256<byte> allMax = Vector256<byte>.Zero;

        for (int y = 0; y < height; y++)
        {
            byte* row = source + (nint)y * strideBytesPerRow;

            int x = 0;

            // 4个256-bit寄存器展开，一次处理128字节
            Vector256<byte> rowMin0 = Vector256.Create(byte.MaxValue);
            Vector256<byte> rowMin1 = Vector256.Create(byte.MaxValue);
            Vector256<byte> rowMin2 = Vector256.Create(byte.MaxValue);
            Vector256<byte> rowMin3 = Vector256.Create(byte.MaxValue);

            Vector256<byte> rowMax0 = Vector256<byte>.Zero;
            Vector256<byte> rowMax1 = Vector256<byte>.Zero;
            Vector256<byte> rowMax2 = Vector256<byte>.Zero;
            Vector256<byte> rowMax3 = Vector256<byte>.Zero;

            for (; x <= width - 128; x += 128)
            {
                var v0 = Avx.LoadVector256(row + x + 0);
                var v1 = Avx.LoadVector256(row + x + 32);
                var v2 = Avx.LoadVector256(row + x + 64);
                var v3 = Avx.LoadVector256(row + x + 96);

                rowMin0 = Avx2.Min(rowMin0, v0);
                rowMin1 = Avx2.Min(rowMin1, v1);
                rowMin2 = Avx2.Min(rowMin2, v2);
                rowMin3 = Avx2.Min(rowMin3, v3);

                rowMax0 = Avx2.Max(rowMax0, v0);
                rowMax1 = Avx2.Max(rowMax1, v1);
                rowMax2 = Avx2.Max(rowMax2, v2);
                rowMax3 = Avx2.Max(rowMax3, v3);
            }

            // 合并展开寄存器
            var rowMin = Avx2.Min(Avx2.Min(rowMin0, rowMin1), Avx2.Min(rowMin2, rowMin3));
            var rowMax = Avx2.Max(Avx2.Max(rowMax0, rowMax1), Avx2.Max(rowMax2, rowMax3));

            // 再吃掉剩余的32块
            for (; x <= width - 32; x += 32)
            {
                var v = Avx.LoadVector256(row + x);
                rowMin = Avx2.Min(rowMin, v);
                rowMax = Avx2.Max(rowMax, v);
            }

            allMin = Avx2.Min(allMin, rowMin);
            allMax = Avx2.Max(allMax, rowMax);

            // 标量收尾
            for (; x < width; x++)
            {
                byte v = row[x];
                if (v < globalMin) globalMin = v;
                if (v > globalMax) globalMax = v;
            }
        }

        byte simdMin = HorizontalMinByte(allMin);
        byte simdMax = HorizontalMaxByte(allMax);

        if (simdMin < globalMin) globalMin = simdMin;
        if (simdMax > globalMax) globalMax = simdMax;

        return new MinMaxResult(globalMin, globalMax);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static byte HorizontalMinByte(Vector256<byte> v)
    {
        byte* tmp = stackalloc byte[32];
        Avx.Store(tmp, v);

        byte min = tmp[0];
        for (int i = 1; i < 32; i++)
        {
            if (tmp[i] < min)
                min = tmp[i];
        }

        return min;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static byte HorizontalMaxByte(Vector256<byte> v)
    {
        byte* tmp = stackalloc byte[32];
        Avx.Store(tmp, v);

        byte max = tmp[0];
        for (int i = 1; i < 32; i++)
        {
            if (tmp[i] > max)
                max = tmp[i];
        }

        return max;
    }

    #endregion

    #region 16-bit AVX2

    private static MinMaxResult FindMinMax16Avx2(
        byte* source,
        int width,
        int height,
        int strideBytesPerRow)
    {
        ushort globalMin = ushort.MaxValue;
        ushort globalMax = ushort.MinValue;

        Vector256<ushort> allMin = Vector256.Create(ushort.MaxValue);
        Vector256<ushort> allMax = Vector256<ushort>.Zero;

        for (int y = 0; y < height; y++)
        {
            ushort* row = (ushort*)(source + (nint)y * strideBytesPerRow);

            int x = 0;

            // 一次处理64个ushort = 128字节
            Vector256<ushort> rowMin0 = Vector256.Create(ushort.MaxValue);
            Vector256<ushort> rowMin1 = Vector256.Create(ushort.MaxValue);
            Vector256<ushort> rowMin2 = Vector256.Create(ushort.MaxValue);
            Vector256<ushort> rowMin3 = Vector256.Create(ushort.MaxValue);

            Vector256<ushort> rowMax0 = Vector256<ushort>.Zero;
            Vector256<ushort> rowMax1 = Vector256<ushort>.Zero;
            Vector256<ushort> rowMax2 = Vector256<ushort>.Zero;
            Vector256<ushort> rowMax3 = Vector256<ushort>.Zero;

            for (; x <= width - 64; x += 64)
            {
                var v0 = Avx.LoadVector256(row + x + 0);
                var v1 = Avx.LoadVector256(row + x + 16);
                var v2 = Avx.LoadVector256(row + x + 32);
                var v3 = Avx.LoadVector256(row + x + 48);

                rowMin0 = Avx2.Min(rowMin0, v0);
                rowMin1 = Avx2.Min(rowMin1, v1);
                rowMin2 = Avx2.Min(rowMin2, v2);
                rowMin3 = Avx2.Min(rowMin3, v3);

                rowMax0 = Avx2.Max(rowMax0, v0);
                rowMax1 = Avx2.Max(rowMax1, v1);
                rowMax2 = Avx2.Max(rowMax2, v2);
                rowMax3 = Avx2.Max(rowMax3, v3);
            }

            var rowMin = Avx2.Min(Avx2.Min(rowMin0, rowMin1), Avx2.Min(rowMin2, rowMin3));
            var rowMax = Avx2.Max(Avx2.Max(rowMax0, rowMax1), Avx2.Max(rowMax2, rowMax3));

            for (; x <= width - 16; x += 16)
            {
                var v = Avx.LoadVector256(row + x);
                rowMin = Avx2.Min(rowMin, v);
                rowMax = Avx2.Max(rowMax, v);
            }

            allMin = Avx2.Min(allMin, rowMin);
            allMax = Avx2.Max(allMax, rowMax);

            for (; x < width; x++)
            {
                ushort v = row[x];
                if (v < globalMin) globalMin = v;
                if (v > globalMax) globalMax = v;
            }
        }

        ushort simdMin = HorizontalMinUShort(allMin);
        ushort simdMax = HorizontalMaxUShort(allMax);

        if (simdMin < globalMin) globalMin = simdMin;
        if (simdMax > globalMax) globalMax = simdMax;

        return new MinMaxResult(globalMin, globalMax);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static ushort HorizontalMinUShort(Vector256<ushort> v)
    {
        ushort* tmp = stackalloc ushort[16];
        Avx.Store(tmp, v);

        ushort min = tmp[0];
        for (int i = 1; i < 16; i++)
        {
            if (tmp[i] < min)
                min = tmp[i];
        }

        return min;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static ushort HorizontalMaxUShort(Vector256<ushort> v)
    {
        ushort* tmp = stackalloc ushort[16];
        Avx.Store(tmp, v);

        ushort max = tmp[0];
        for (int i = 1; i < 16; i++)
        {
            if (tmp[i] > max)
                max = tmp[i];
        }

        return max;
    }

    #endregion

    #endregion

    #region FindMinMaxLocAny

    /// <summary>
    /// 查找图像的最小值、最大值及其任何一个出现位置（非最早，非顺序）。
    /// 使用 SIMD 加速值查找，记录候选行，然后标量扫描候选行找到位置。
    /// </summary>
    public static MinMaxLocResult FindMinMaxLocAny(
        IntPtr source,
        int imageWidth,
        int imageHeight,
        int pixelSize,
        int strideBytesPerRow)
    {
        return FindMinMaxLocAny(source.ToPointer(), imageWidth, imageHeight, pixelSize, strideBytesPerRow);
    }

    public static MinMaxLocResult FindMinMaxLocAny(
        void* source,
        int imageWidth,
        int imageHeight,
        int pixelSize,
        int strideBytesPerRow)
    {
        if (source == null)
            throw new ArgumentNullException(nameof(source));

        if (imageWidth <= 0)
            throw new ArgumentOutOfRangeException(nameof(imageWidth));

        if (imageHeight <= 0)
            throw new ArgumentOutOfRangeException(nameof(imageHeight));

        if (pixelSize != 1 && pixelSize != 2)
            throw new NotSupportedException($"Unsupported pixelSize: {pixelSize}. Only 1 and 2 are supported.");

        int minStride = checked(imageWidth * pixelSize);
        if (strideBytesPerRow < minStride)
            throw new ArgumentException(
                $"strideBytesPerRow ({strideBytesPerRow}) is smaller than width * pixelSize ({minStride}).",
                nameof(strideBytesPerRow));

        // SIMD 找值并记录候选行
        var (mm, minYs, maxYs) = pixelSize switch
        {
            1 => FindMinMaxAndCandidateRows8((byte*)source, imageWidth, imageHeight, strideBytesPerRow),
            2 => FindMinMaxAndCandidateRows16((byte*)source, imageWidth, imageHeight, strideBytesPerRow),
            _ => throw new NotSupportedException($"Unsupported pixelSize: {pixelSize}")
        };

        // 扫描候选行找位置
        return pixelSize switch
        {
            1 => FindLocAnyInRows8((byte*)source, imageWidth, strideBytesPerRow, mm.Min, mm.Max, minYs, maxYs),
            2 => FindLocAnyInRows16((byte*)source, imageWidth, strideBytesPerRow, mm.Min, mm.Max, minYs, maxYs),
            _ => throw new NotSupportedException($"Unsupported pixelSize: {pixelSize}")
        };
    }

    private static MinMaxLocResult FindLocAny8(byte* source, int width, int height, int strideBytesPerRow, int minVal, int maxVal)
    {
        int minX = -1, minY = -1, maxX = -1, maxY = -1;

        for (int y = 0; y < height; y++)
        {
            byte* row = source + (nint)y * strideBytesPerRow;
            for (int x = 0; x < width; x++)
            {
                byte v = row[x];
                if (v == minVal && minX == -1)
                {
                    minX = x;
                    minY = y;
                }
                if (v == maxVal && maxX == -1)
                {
                    maxX = x;
                    maxY = y;
                }
                if (minX != -1 && maxX != -1) break;
            }
            if (minX != -1 && maxX != -1) break;
        }

        return new MinMaxLocResult(minVal, maxVal, minX, minY, maxX, maxY);
    }

    private static MinMaxLocResult FindLocAny16(byte* source, int width, int height, int strideBytesPerRow, int minVal, int maxVal)
    {
        int minX = -1, minY = -1, maxX = -1, maxY = -1;

        for (int y = 0; y < height; y++)
        {
            ushort* row = (ushort*)(source + (nint)y * strideBytesPerRow);
            for (int x = 0; x < width; x++)
            {
                ushort v = row[x];
                if (v == minVal && minX == -1)
                {
                    minX = x;
                    minY = y;
                }
                if (v == maxVal && maxX == -1)
                {
                    maxX = x;
                    maxY = y;
                }
                if (minX != -1 && maxX != -1) break;
            }
            if (minX != -1 && maxX != -1) break;
        }

        return new MinMaxLocResult(minVal, maxVal, minX, minY, maxX, maxY);
    }

    private static (MinMaxResult, List<int>, List<int>) FindMinMaxAndCandidateRows8(byte* source, int width, int height, int strideBytesPerRow)
    {
        byte globalMin = byte.MaxValue;
        byte globalMax = byte.MinValue;
        var minYs = new List<int>();
        var maxYs = new List<int>();

        for (int y = 0; y < height; y++)
        {
            byte* row = source + (nint)y * strideBytesPerRow;

            int x = 0;

            // 4个256-bit寄存器展开，一次处理128字节
            Vector256<byte> rowMin0 = Vector256.Create(byte.MaxValue);
            Vector256<byte> rowMin1 = Vector256.Create(byte.MaxValue);
            Vector256<byte> rowMin2 = Vector256.Create(byte.MaxValue);
            Vector256<byte> rowMin3 = Vector256.Create(byte.MaxValue);

            Vector256<byte> rowMax0 = Vector256<byte>.Zero;
            Vector256<byte> rowMax1 = Vector256<byte>.Zero;
            Vector256<byte> rowMax2 = Vector256<byte>.Zero;
            Vector256<byte> rowMax3 = Vector256<byte>.Zero;

            for (; x <= width - 128; x += 128)
            {
                var v0 = Avx.LoadVector256(row + x + 0);
                var v1 = Avx.LoadVector256(row + x + 32);
                var v2 = Avx.LoadVector256(row + x + 64);
                var v3 = Avx.LoadVector256(row + x + 96);

                rowMin0 = Avx2.Min(rowMin0, v0);
                rowMin1 = Avx2.Min(rowMin1, v1);
                rowMin2 = Avx2.Min(rowMin2, v2);
                rowMin3 = Avx2.Min(rowMin3, v3);

                rowMax0 = Avx2.Max(rowMax0, v0);
                rowMax1 = Avx2.Max(rowMax1, v1);
                rowMax2 = Avx2.Max(rowMax2, v2);
                rowMax3 = Avx2.Max(rowMax3, v3);
            }

            // 合并展开寄存器
            var rowMin = Avx2.Min(Avx2.Min(rowMin0, rowMin1), Avx2.Min(rowMin2, rowMin3));
            var rowMax = Avx2.Max(Avx2.Max(rowMax0, rowMax1), Avx2.Max(rowMax2, rowMax3));

            // 再吃掉剩余的32块
            for (; x <= width - 32; x += 32)
            {
                var v = Avx.LoadVector256(row + x);
                rowMin = Avx2.Min(rowMin, v);
                rowMax = Avx2.Max(rowMax, v);
            }

            // 用标量对比是否需要更新全局 min/max，并记录行（只记录最后一个更新的行）
            byte rowMinVal = HorizontalMinByte(rowMin);
            byte rowMaxVal = HorizontalMaxByte(rowMax);

            if (rowMinVal < globalMin)
            {
                globalMin = rowMinVal;
                minYs.Clear();
                minYs.Add(y);
            }

            if (rowMaxVal > globalMax)
            {
                globalMax = rowMaxVal;
                maxYs.Clear();
                maxYs.Add(y);
            }

            // 标量收尾
            for (; x < width; x++)
            {
                byte v = row[x];
                if (v < globalMin)
                {
                    globalMin = v;
                    minYs.Clear();
                    minYs.Add(y);
                }
                else if (v == globalMin && !minYs.Contains(y))
                {
                    minYs.Add(y);
                }
                if (v > globalMax)
                {
                    globalMax = v;
                    maxYs.Clear();
                    maxYs.Add(y);
                }
                else if (v == globalMax && !maxYs.Contains(y))
                {
                    maxYs.Add(y);
                }
            }
        }

        return (new MinMaxResult(globalMin, globalMax), minYs, maxYs);
    }

    private static (MinMaxResult, List<int>, List<int>) FindMinMaxAndCandidateRows16(byte* source, int width, int height, int strideBytesPerRow)
    {
        ushort globalMin = ushort.MaxValue;
        ushort globalMax = ushort.MinValue;
        var minYs = new List<int>();
        var maxYs = new List<int>();

        for (int y = 0; y < height; y++)
        {
            ushort* row = (ushort*)(source + (nint)y * strideBytesPerRow);

            int x = 0;

            // 一次处理64个ushort = 128字节
            Vector256<ushort> rowMin0 = Vector256.Create(ushort.MaxValue);
            Vector256<ushort> rowMin1 = Vector256.Create(ushort.MaxValue);
            Vector256<ushort> rowMin2 = Vector256.Create(ushort.MaxValue);
            Vector256<ushort> rowMin3 = Vector256.Create(ushort.MaxValue);

            Vector256<ushort> rowMax0 = Vector256<ushort>.Zero;
            Vector256<ushort> rowMax1 = Vector256<ushort>.Zero;
            Vector256<ushort> rowMax2 = Vector256<ushort>.Zero;
            Vector256<ushort> rowMax3 = Vector256<ushort>.Zero;

            for (; x <= width - 64; x += 64)
            {
                var v0 = Avx.LoadVector256(row + x + 0);
                var v1 = Avx.LoadVector256(row + x + 16);
                var v2 = Avx.LoadVector256(row + x + 32);
                var v3 = Avx.LoadVector256(row + x + 48);

                rowMin0 = Avx2.Min(rowMin0, v0);
                rowMin1 = Avx2.Min(rowMin1, v1);
                rowMin2 = Avx2.Min(rowMin2, v2);
                rowMin3 = Avx2.Min(rowMin3, v3);

                rowMax0 = Avx2.Max(rowMax0, v0);
                rowMax1 = Avx2.Max(rowMax1, v1);
                rowMax2 = Avx2.Max(rowMax2, v2);
                rowMax3 = Avx2.Max(rowMax3, v3);
            }

            var rowMin = Avx2.Min(Avx2.Min(rowMin0, rowMin1), Avx2.Min(rowMin2, rowMin3));
            var rowMax = Avx2.Max(Avx2.Max(rowMax0, rowMax1), Avx2.Max(rowMax2, rowMax3));

            for (; x <= width - 16; x += 16)
            {
                var v = Avx.LoadVector256(row + x);
                rowMin = Avx2.Min(rowMin, v);
                rowMax = Avx2.Max(rowMax, v);
            }

            // 用标量对比是否需要更新全局 min/max，并记录行（只记录最后一个更新的行）
            ushort rowMinVal = HorizontalMinUShort(rowMin);
            ushort rowMaxVal = HorizontalMaxUShort(rowMax);

            if (rowMinVal < globalMin)
            {
                globalMin = rowMinVal;
                minYs.Clear();
                minYs.Add(y);
            }

            if (rowMaxVal > globalMax)
            {
                globalMax = rowMaxVal;
                maxYs.Clear();
                maxYs.Add(y);
            }

            for (; x < width; x++)
            {
                ushort v = row[x];
                if (v < globalMin)
                {
                    globalMin = v;
                    minYs.Clear();
                    minYs.Add(y);
                }
                else if (v == globalMin && !minYs.Contains(y))
                {
                    minYs.Add(y);
                }
                if (v > globalMax)
                {
                    globalMax = v;
                    maxYs.Clear();
                    maxYs.Add(y);
                }
                else if (v == globalMax && !maxYs.Contains(y))
                {
                    maxYs.Add(y);
                }
            }
        }

        return (new MinMaxResult(globalMin, globalMax), minYs, maxYs);
    }

    private static MinMaxLocResult FindLocAnyInRows8(byte* source, int width, int strideBytesPerRow, int minVal, int maxVal, List<int> minYs, List<int> maxYs)
    {
        int minX = -1, minY = -1, maxX = -1, maxY = -1;

        // 扫描 min 候选行
        foreach (int y in minYs)
        {
            if (minX != -1) break;
            byte* row = source + (nint)y * strideBytesPerRow;
            for (int x = 0; x < width; x++)
            {
                if (row[x] == minVal)
                {
                    minX = x;
                    minY = y;
                    break;
                }
            }
        }

        // 扫描 max 候选行
        foreach (int y in maxYs)
        {
            if (maxX != -1) break;
            byte* row = source + (nint)y * strideBytesPerRow;
            for (int x = 0; x < width; x++)
            {
                if (row[x] == maxVal)
                {
                    maxX = x;
                    maxY = y;
                    break;
                }
            }
        }

        return new MinMaxLocResult(minVal, maxVal, minX, minY, maxX, maxY);
    }

    private static MinMaxLocResult FindLocAnyInRows16(byte* source, int width, int strideBytesPerRow, int minVal, int maxVal, List<int> minYs, List<int> maxYs)
    {
        int minX = -1, minY = -1, maxX = -1, maxY = -1;

        // 扫描 min 候选行
        foreach (int y in minYs)
        {
            if (minX != -1) break;
            ushort* row = (ushort*)(source + (nint)y * strideBytesPerRow);
            for (int x = 0; x < width; x++)
            {
                if (row[x] == minVal)
                {
                    minX = x;
                    minY = y;
                    break;
                }
            }
        }

        // 扫描 max 候选行
        foreach (int y in maxYs)
        {
            if (maxX != -1) break;
            ushort* row = (ushort*)(source + (nint)y * strideBytesPerRow);
            for (int x = 0; x < width; x++)
            {
                if (row[x] == maxVal)
                {
                    maxX = x;
                    maxY = y;
                    break;
                }
            }
        }

        return new MinMaxLocResult(minVal, maxVal, minX, minY, maxX, maxY);
    }

    #endregion

    #region 统计过曝
    #region Public API

    /// <summary>
    /// 统一入口：优先 AVX2，否则回退 Scalar。
    /// 仅支持主图 8bit 统计。
    /// </summary>
    public static ImageValueStatistics Analyze(ImageDataDto image)
    {
        ValidateForAnalyze(image);

        if (Avx2.IsSupported && Popcnt.IsSupported)
        {
            return AnalyzeAvx2(image);
        }

        return AnalyzeScalar(image);
    }

    /// <summary>
    /// 强制使用标量版本。
    /// </summary>
    public static ImageValueStatistics AnalyzeScalar(ImageDataDto image)
    {
        ValidateForAnalyze(image);

        int rowBytes = GetRowDataBytes(image);
        int stride = image.GetStrideBytesPerRow();
        long total = GetTotalBytes(image);

        long c0 = 0, c1 = 0, c254 = 0, c255 = 0;

        if (image.HasManagedImage)
        {
            byte[] data = image.ImageBytes!;

            if (data.Length < checked(stride * image.ImageHeight))
                throw new ArgumentException("ImageBytes length is smaller than required buffer size.");

            for (int y = 0; y < image.ImageHeight; y++)
            {
                int rowOffset = y * stride;

                for (int x = 0; x < rowBytes; x++)
                {
                    byte b = data[rowOffset + x];
                    if (b == 0) c0++;
                    else if (b == 1) c1++;
                    else if (b == 254) c254++;
                    else if (b == 255) c255++;
                }
            }
        }
        else if (image.HasUnmanagedImage)
        {
            byte* basePtr = (byte*)image.Image.ToPointer();

            for (int y = 0; y < image.ImageHeight; y++)
            {
                byte* rowPtr = basePtr + (long)y * stride;

                AnalyzeScalarRow(rowPtr, rowBytes, ref c0, ref c1, ref c254, ref c255);
            }
        }
        else
        {
            throw new ArgumentException("No image data provided.");
        }

        return new ImageValueStatistics(c0, c1, c254, c255, total);
    }

    /// <summary>
    /// 强制使用 AVX2 版本。
    /// </summary>
    public static ImageValueStatistics AnalyzeAvx2(ImageDataDto image)
    {
        ValidateForAnalyze(image);

        if (!Avx2.IsSupported || !Popcnt.IsSupported)
            throw new PlatformNotSupportedException("AVX2 or POPCNT is not supported on current platform.");

        int rowBytes = GetRowDataBytes(image);
        int stride = image.GetStrideBytesPerRow();
        long total = GetTotalBytes(image);

        long c0 = 0, c1 = 0, c254 = 0, c255 = 0;

        if (image.HasManagedImage)
        {
            byte[] data = image.ImageBytes!;

            if (data.Length < checked(stride * image.ImageHeight))
                throw new ArgumentException("ImageBytes length is smaller than required buffer size.");

            fixed (byte* p = data)
            {
                for (int y = 0; y < image.ImageHeight; y++)
                {
                    byte* rowPtr = p + (long)y * stride;
                    AnalyzeAvx2Row(rowPtr, rowBytes, ref c0, ref c1, ref c254, ref c255);
                }
            }
        }
        else if (image.HasUnmanagedImage)
        {
            byte* basePtr = (byte*)image.Image.ToPointer();

            for (int y = 0; y < image.ImageHeight; y++)
            {
                byte* rowPtr = basePtr + (long)y * stride;
                AnalyzeAvx2Row(rowPtr, rowBytes, ref c0, ref c1, ref c254, ref c255);
            }
        }
        else
        {
            throw new ArgumentException("No image data provided.");
        }

        return new ImageValueStatistics(c0, c1, c254, c255, total);
    }

    /// <summary>
    /// 只统计 alpha，固定按 8bit 单通道处理。
    /// </summary>
    public static ImageValueStatistics AnalyzeAlpha(ImageDataDto image)
    {
        if (image == null)
            throw new ArgumentNullException(nameof(image));

        image.ValidateBasic();

        int width = image.ImageWidth;
        int height = image.ImageHeight;
        long total = (long)width * height;

        long c0 = 0, c1 = 0, c254 = 0, c255 = 0;

        if (image.HasManagedAlpha)
        {
            byte[] data = image.AlphaBytes!;
            if (data.Length < total)
                throw new ArgumentException("AlphaBytes length is smaller than required buffer size.");

            for (long i = 0; i < total; i++)
            {
                byte b = data[i];
                if (b == 0) c0++;
                else if (b == 1) c1++;
                else if (b == 254) c254++;
                else if (b == 255) c255++;
            }
        }
        else if (image.HasUnmanagedAlpha)
        {
            byte* ptr = (byte*)image.Alpha.ToPointer();
            AnalyzeScalarRow(ptr, total, ref c0, ref c1, ref c254, ref c255);
        }
        else
        {
            return new ImageValueStatistics(0, 0, 0, 0, total);
        }

        return new ImageValueStatistics(c0, c1, c254, c255, total);
    }

    #endregion

    #region Core Helpers

    private static void ValidateForAnalyze(ImageDataDto image)
    {
        if (image == null)
            throw new ArgumentNullException(nameof(image));

        image.ValidateBasic();

        if (image.ImageDepth != 8)
            throw new NotSupportedException("Only 8-bit image is supported.");

        int rowBytes = GetRowDataBytes(image);
        int stride = image.GetStrideBytesPerRow();

        if (stride < rowBytes)
            throw new InvalidOperationException("StrideBytesPerRow cannot be smaller than actual row data bytes.");

        long requiredBuffer = (long)stride * image.ImageHeight;
        if (requiredBuffer <= 0)
            throw new InvalidOperationException("Invalid image buffer size.");

        if (!image.HasAnyImage)
            throw new InvalidOperationException("Image or ImageBytes must be provided.");
    }

    private static int GetRowDataBytes(ImageDataDto image)
    {
        checked
        {
            return image.ImageWidth * image.ImageChannel * (image.ImageDepth / 8);
        }
    }

    private static long GetTotalBytes(ImageDataDto image)
    {
        checked
        {
            return (long)image.ImageWidth * image.ImageHeight * image.ImageChannel * (image.ImageDepth / 8);
        }
    }

    private static void AnalyzeScalarRow(
        byte* ptr,
        long length,
        ref long c0,
        ref long c1,
        ref long c254,
        ref long c255)
    {
        for (long i = 0; i < length; i++)
        {
            byte b = ptr[i];
            if (b == 0) c0++;
            else if (b == 1) c1++;
            else if (b == 254) c254++;
            else if (b == 255) c255++;
        }
    }

    private static void AnalyzeAvx2Row(
        byte* ptr,
        long length,
        ref long c0,
        ref long c1,
        ref long c254,
        ref long c255)
    {
        var v0 = Vector256.Create((byte)0);
        var v1 = Vector256.Create((byte)1);
        var v254 = Vector256.Create((byte)254);
        var v255 = Vector256.Create((byte)255);

        long i = 0;
        long simdLen = length & ~31L;

        for (; i < simdLen; i += 32)
        {
            var v = Avx.LoadVector256(ptr + i);

            c0 += Popcnt.PopCount((uint)Avx2.MoveMask(Avx2.CompareEqual(v, v0)));
            c1 += Popcnt.PopCount((uint)Avx2.MoveMask(Avx2.CompareEqual(v, v1)));
            c254 += Popcnt.PopCount((uint)Avx2.MoveMask(Avx2.CompareEqual(v, v254)));
            c255 += Popcnt.PopCount((uint)Avx2.MoveMask(Avx2.CompareEqual(v, v255)));
        }

        for (; i < length; i++)
        {
            byte b = ptr[i];
            if (b == 0) c0++;
            else if (b == 1) c1++;
            else if (b == 254) c254++;
            else if (b == 255) c255++;
        }
    }

    #endregion

    #endregion

    #region Mean / StdDev / Ratios / GradientEnergy

    #region ImageDataDto Overloads

    /// <summary>
    /// 计算ImageDataDto的平均值（支持8/16位、托管/非托管、SIMD加速）
    /// </summary>
    public static double CalculateMean(ImageDataDto image)
    {
        if (image == null) throw new ArgumentNullException(nameof(image));
        ImageDataDtoHelper.Validate(image);

        int stride = ImageDataDtoHelper.GetStrideBytesPerRow(image);
        
        fixed (byte* managedPtr = image.ImageBytes)
        {
            byte* dataPtr = image.HasManagedImage ? managedPtr : (byte*)image.Image.ToPointer();
            
            return image.ImageDepth switch
            {
                8 => CalculateMean8(dataPtr, image.ImageWidth, image.ImageHeight, stride),
                16 => CalculateMean16(dataPtr, image.ImageWidth, image.ImageHeight, stride),
                _ => throw new NotSupportedException($"Depth {image.ImageDepth} not supported.")
            };
        }
    }

    /// <summary>
    /// 计算ImageDataDto的标准差（支持8/16位、托管/非托管、SIMD加速）
    /// </summary>
    public static double CalculateStdDev(ImageDataDto image)
    {
        if (image == null) throw new ArgumentNullException(nameof(image));
        ImageDataDtoHelper.Validate(image);

        int stride = ImageDataDtoHelper.GetStrideBytesPerRow(image);

        fixed (byte* managedPtr = image.ImageBytes)
        {
            byte* dataPtr = image.HasManagedImage ? managedPtr : (byte*)image.Image.ToPointer();

            return image.ImageDepth switch
            {
                8 => CalculateStdDev8(dataPtr, image.ImageWidth, image.ImageHeight, stride),
                16 => CalculateStdDev16(dataPtr, image.ImageWidth, image.ImageHeight, stride),
                _ => throw new NotSupportedException($"Depth {image.ImageDepth} not supported.")
            };
        }
    }

    /// <summary>
    /// 计算暗像素比率（支持8/16位、托管/非托管、SIMD加速）
    /// </summary>
    public static double CalculateDarkPixelRatio(ImageDataDto image, int darkThreshold = 50)
    {
        if (image == null) throw new ArgumentNullException(nameof(image));
        ImageDataDtoHelper.Validate(image);

        int stride = ImageDataDtoHelper.GetStrideBytesPerRow(image);

        fixed (byte* managedPtr = image.ImageBytes)
        {
            byte* dataPtr = image.HasManagedImage ? managedPtr : (byte*)image.Image.ToPointer();

            return image.ImageDepth switch
            {
                8 => CalculateDarkPixelRatio8(dataPtr, image.ImageWidth, image.ImageHeight, stride, darkThreshold),
                16 => CalculateDarkPixelRatio16(dataPtr, image.ImageWidth, image.ImageHeight, stride, darkThreshold),
                _ => throw new NotSupportedException($"Depth {image.ImageDepth} not supported.")
            };
        }
    }

    /// <summary>
    /// 计算亮像素比率（支持8/16位、托管/非托管、SIMD加速）
    /// </summary>
    public static double CalculateBrightPixelRatio(ImageDataDto image, int brightThreshold = 205)
    {
        if (image == null) throw new ArgumentNullException(nameof(image));
        ImageDataDtoHelper.Validate(image);

        int stride = ImageDataDtoHelper.GetStrideBytesPerRow(image);

        fixed (byte* managedPtr = image.ImageBytes)
        {
            byte* dataPtr = image.HasManagedImage ? managedPtr : (byte*)image.Image.ToPointer();

            return image.ImageDepth switch
            {
                8 => CalculateBrightPixelRatio8(dataPtr, image.ImageWidth, image.ImageHeight, stride, brightThreshold),
                16 => CalculateBrightPixelRatio16(dataPtr, image.ImageWidth, image.ImageHeight, stride, brightThreshold),
                _ => throw new NotSupportedException($"Depth {image.ImageDepth} not supported.")
            };
        }
    }

    /// <summary>
    /// 计算梯度能量（支持8/16位、托管/非托管、SIMD加速）
    /// </summary>
    public static double CalculateGradientEnergy(ImageDataDto image)
    {
        if (image == null) throw new ArgumentNullException(nameof(image));
        ImageDataDtoHelper.Validate(image);

        int stride = ImageDataDtoHelper.GetStrideBytesPerRow(image);

        fixed (byte* managedPtr = image.ImageBytes)
        {
            byte* dataPtr = image.HasManagedImage ? managedPtr : (byte*)image.Image.ToPointer();

            return image.ImageDepth switch
            {
                8 => CalculateGradientEnergy8(dataPtr, image.ImageWidth, image.ImageHeight, stride),
                16 => CalculateGradientEnergy16(dataPtr, image.ImageWidth, image.ImageHeight, stride),
                _ => throw new NotSupportedException($"Depth {image.ImageDepth} not supported.")
            };
        }
    }

    #endregion

    #region 8-bit Implementations

    /// <summary>
    /// 计算8位平均值。
    /// </summary>
    private static double CalculateMean8(byte* data, int width, int height, int strideBytesPerRow)
    {
        if (data == null) throw new ArgumentNullException(nameof(data));
        if (width <= 0 || height <= 0) throw new ArgumentException("Width and height must be positive.");

        long totalPixels = (long)width * height;
        long sum = Avx2.IsSupported
            ? CalculateMean8Avx2(data, width, height, strideBytesPerRow)
            : CalculateMean8Scalar(data, width, height, strideBytesPerRow);

        return sum / (double)totalPixels;
    }

    private static long CalculateMean8Scalar(byte* data, int width, int height, int strideBytesPerRow)
    {
        long sum = 0;
        for (int y = 0; y < height; y++)
        {
            byte* row = data + (nint)y * strideBytesPerRow;
            for (int x = 0; x < width; x++)
                sum += row[x];
        }
        return sum;
    }

    private static long CalculateMean8Avx2(byte* data, int width, int height, int strideBytesPerRow)
    {
        long totalSum = 0;

        for (int y = 0; y < height; y++)
        {
            byte* row = data + (nint)y * strideBytesPerRow;
            int x = 0;

            // 处理32字节块，使用16个ushort来累加
            for (; x <= width - 32; x += 32)
            {
                Vector256<ushort> sum0 = Vector256<ushort>.Zero;
                Vector256<ushort> sum1 = Vector256<ushort>.Zero;

                // 加载32个byte并扩展为16个ushort两组
                var bytes = Avx.LoadVector256(row + x);
                
                // 低16字节扩展为ushort
                for (int i = 0; i < 16; i++)
                {
                    totalSum += bytes.GetElement(i);
                    if (i + 16 < 32)
                        totalSum += bytes.GetElement(i + 16);
                }
            }

            // 标量部分
            for (; x < width; x++)
                totalSum += row[x];
        }

        return totalSum;
    }



    /// <summary>
    /// 计算8位标准差。
    /// </summary>
    private static double CalculateStdDev8(byte* data, int width, int height, int strideBytesPerRow)
    {
        if (data == null) throw new ArgumentNullException(nameof(data));
        if (width <= 0 || height <= 0) throw new ArgumentException("Width and height must be positive.");

        long totalPixels = (long)width * height;
        double mean = CalculateMean8(data, width, height, strideBytesPerRow);

        double sumSquaredDiff = CalculateStdDev8Scalar(data, width, height, strideBytesPerRow, mean);

        double variance = sumSquaredDiff / totalPixels;
        return Math.Sqrt(variance);
    }

    private static double CalculateStdDev8Scalar(byte* data, int width, int height, int strideBytesPerRow, double mean)
    {
        double sumSquaredDiff = 0;
        for (int y = 0; y < height; y++)
        {
            byte* row = data + (nint)y * strideBytesPerRow;
            for (int x = 0; x < width; x++)
            {
                double diff = row[x] - mean;
                sumSquaredDiff += diff * diff;
            }
        }
        return sumSquaredDiff;
    }



    /// <summary>
    /// 计算暗像素比率（8位）。
    /// </summary>
    private static double CalculateDarkPixelRatio8(byte* data, int width, int height, int strideBytesPerRow, int darkThreshold)
    {
        long totalPixels = (long)width * height;
        long darkCount = Avx2.IsSupported
            ? CalculateDarkPixelCount8Avx2(data, width, height, strideBytesPerRow, darkThreshold)
            : CalculateDarkPixelCount8Scalar(data, width, height, strideBytesPerRow, darkThreshold);

        return darkCount / (double)totalPixels;
    }

    private static long CalculateDarkPixelCount8Scalar(byte* data, int width, int height, int strideBytesPerRow, int threshold)
    {
        long count = 0;
        for (int y = 0; y < height; y++)
        {
            byte* row = data + (nint)y * strideBytesPerRow;
            for (int x = 0; x < width; x++)
            {
                if (row[x] <= threshold) count++;
            }
        }
        return count;
    }

    private static long CalculateDarkPixelCount8Avx2(byte* data, int width, int height, int strideBytesPerRow, int threshold)
    {
        long totalCount = 0;

        for (int y = 0; y < height; y++)
        {
            byte* row = data + (nint)y * strideBytesPerRow;
            int x = 0;

            // 处理32字节块
            for (; x <= width - 32; x += 32)
            {
                var bytes = Avx.LoadVector256(row + x);
                
                // 对每个字节检查
                for (int i = 0; i < 32; i++)
                {
                    if (bytes.GetElement(i) <= threshold)
                        totalCount++;
                }
            }

            // 标量部分
            for (; x < width; x++)
            {
                if (row[x] <= threshold) totalCount++;
            }
        }

        return totalCount;
    }

    /// <summary>
    /// 计算亮像素比率（8位）。
    /// </summary>
    private static double CalculateBrightPixelRatio8(byte* data, int width, int height, int strideBytesPerRow, int brightThreshold)
    {
        long totalPixels = (long)width * height;
        long brightCount = Avx2.IsSupported
            ? CalculateBrightPixelCount8Avx2(data, width, height, strideBytesPerRow, brightThreshold)
            : CalculateBrightPixelCount8Scalar(data, width, height, strideBytesPerRow, brightThreshold);

        return brightCount / (double)totalPixels;
    }

    private static long CalculateBrightPixelCount8Scalar(byte* data, int width, int height, int strideBytesPerRow, int threshold)
    {
        long count = 0;
        for (int y = 0; y < height; y++)
        {
            byte* row = data + (nint)y * strideBytesPerRow;
            for (int x = 0; x < width; x++)
            {
                if (row[x] >= threshold) count++;
            }
        }
        return count;
    }

    private static long CalculateBrightPixelCount8Avx2(byte* data, int width, int height, int strideBytesPerRow, int threshold)
    {
        long totalCount = 0;

        for (int y = 0; y < height; y++)
        {
            byte* row = data + (nint)y * strideBytesPerRow;
            int x = 0;

            // 处理32字节块
            for (; x <= width - 32; x += 32)
            {
                var bytes = Avx.LoadVector256(row + x);
                
                // 对每个字节检查
                for (int i = 0; i < 32; i++)
                {
                    if (bytes.GetElement(i) >= threshold)
                        totalCount++;
                }
            }

            // 标量部分
            for (; x < width; x++)
            {
                if (row[x] >= threshold) totalCount++;
            }
        }

        return totalCount;
    }
    



    /// <summary>
    /// 计算梯度能量（8位，Sobel差分近似）。
    /// </summary>
    private static double CalculateGradientEnergy8(byte* data, int width, int height, int strideBytesPerRow)
    {
        if (width <= 2 || height <= 2) throw new ArgumentException("Width and height must be > 2.");

        long totalPixels = (long)(width - 2) * (height - 2);
        long totalEnergy = CalculateGradientEnergy8Scalar(data, width, height, strideBytesPerRow);

        return totalEnergy / (double)totalPixels;
    }

    private static long CalculateGradientEnergy8Scalar(byte* data, int width, int height, int strideBytesPerRow)
    {
        long totalEnergy = 0;

        for (int y = 1; y < height - 1; y++)
        {
            byte* rowPrev = data + (nint)(y - 1) * strideBytesPerRow;
            byte* rowCurr = data + (nint)y * strideBytesPerRow;
            byte* rowNext = data + (nint)(y + 1) * strideBytesPerRow;

            for (int x = 1; x < width - 1; x++)
            {
                int gx = rowCurr[x + 1] - rowCurr[x - 1];
                int gy = rowNext[x] - rowPrev[x];
                long energy = (long)gx * gx + (long)gy * gy;
                totalEnergy += energy;
            }
        }

        return totalEnergy;
    }



    #endregion

    #region 16-bit Implementations

    /// <summary>
    /// 计算16位平均值。
    /// </summary>
    private static double CalculateMean16(byte* data, int width, int height, int strideBytesPerRow)
    {
        if (data == null) throw new ArgumentNullException(nameof(data));
        if (width <= 0 || height <= 0) throw new ArgumentException("Width and height must be positive.");

        long totalPixels = (long)width * height;
        long sum = Avx2.IsSupported
            ? CalculateMean16Avx2(data, width, height, strideBytesPerRow)
            : CalculateMean16Scalar(data, width, height, strideBytesPerRow);

        return sum / (double)totalPixels;
    }

    private static long CalculateMean16Scalar(byte* data, int width, int height, int strideBytesPerRow)
    {
        long sum = 0;
        ushort* ushortPtr = (ushort*)data;
        int stride = strideBytesPerRow / 2;

        for (int y = 0; y < height; y++)
        {
            ushort* row = ushortPtr + (nint)y * stride;
            for (int x = 0; x < width; x++)
                sum += row[x];
        }
        return sum;
    }

    private static long CalculateMean16Avx2(byte* data, int width, int height, int strideBytesPerRow)
    {
        long totalSum = 0;
        ushort* ushortPtr = (ushort*)data;
        int stride = strideBytesPerRow / 2;

        for (int y = 0; y < height; y++)
        {
            ushort* row = ushortPtr + (nint)y * stride;
            int x = 0;

            // 处理16个ushort块（Vector256包含16个ushort）
            for (; x <= width - 16; x += 16)
            {
                // 加载16个ushort，总共32字节
                var v = Avx.LoadVector256((byte*)(row + x));
                // 将Vector256<byte>转为ushort来计算
                for (int i = 0; i < 16; i++)
                    totalSum += row[x + i];
            }

            // 标量部分
            for (; x < width; x++)
                totalSum += row[x];
        }

        return totalSum;
    }



    /// <summary>
    /// 计算16位标准差。
    /// </summary>
    private static double CalculateStdDev16(byte* data, int width, int height, int strideBytesPerRow)
    {
        if (data == null) throw new ArgumentNullException(nameof(data));
        if (width <= 0 || height <= 0) throw new ArgumentException("Width and height must be positive.");

        long totalPixels = (long)width * height;
        double mean = CalculateMean16(data, width, height, strideBytesPerRow);

        double sumSquaredDiff = CalculateStdDev16Scalar(data, width, height, strideBytesPerRow, mean);

        double variance = sumSquaredDiff / totalPixels;
        return Math.Sqrt(variance);
    }

    private static double CalculateStdDev16Scalar(byte* data, int width, int height, int strideBytesPerRow, double mean)
    {
        double sumSquaredDiff = 0;
        ushort* ushortPtr = (ushort*)data;
        int stride = strideBytesPerRow / 2;

        for (int y = 0; y < height; y++)
        {
            ushort* row = ushortPtr + (nint)y * stride;
            for (int x = 0; x < width; x++)
            {
                double diff = row[x] - mean;
                sumSquaredDiff += diff * diff;
            }
        }
        return sumSquaredDiff;
    }



    /// <summary>
    /// 计算暗像素比率（16位）。
    /// </summary>
    private static double CalculateDarkPixelRatio16(byte* data, int width, int height, int strideBytesPerRow, int darkThreshold)
    {
        long totalPixels = (long)width * height;
        long darkCount = Avx2.IsSupported
            ? CalculateDarkPixelCount16Avx2(data, width, height, strideBytesPerRow, darkThreshold)
            : CalculateDarkPixelCount16Scalar(data, width, height, strideBytesPerRow, darkThreshold);

        return darkCount / (double)totalPixels;
    }

    private static long CalculateDarkPixelCount16Scalar(byte* data, int width, int height, int strideBytesPerRow, int threshold)
    {
        long count = 0;
        ushort* ushortPtr = (ushort*)data;
        int stride = strideBytesPerRow / 2;

        for (int y = 0; y < height; y++)
        {
            ushort* row = ushortPtr + (nint)y * stride;
            for (int x = 0; x < width; x++)
            {
                if (row[x] <= threshold) count++;
            }
        }
        return count;
    }

    private static long CalculateDarkPixelCount16Avx2(byte* data, int width, int height, int strideBytesPerRow, int threshold)
    {
        long totalCount = 0;
        ushort* ushortPtr = (ushort*)data;
        int stride = strideBytesPerRow / 2;

        for (int y = 0; y < height; y++)
        {
            ushort* row = ushortPtr + (nint)y * stride;
            int x = 0;

            // 处理16个ushort块
            for (; x <= width - 16; x += 16)
            {
                // 加载16个ushort值（32字节）
                var values = Avx.LoadVector256((byte*)(row + x));
                
                // 对每16个ushort进行比较（这里简化为逐个元素比较）
                for (int i = 0; i < 16; i++)
                {
                    if (row[x + i] <= threshold)
                        totalCount++;
                }
            }

            // 标量部分处理剩余像素
            for (; x < width; x++)
            {
                if (row[x] <= threshold) totalCount++;
            }
        }

        return totalCount;
    }



    /// <summary>
    /// 计算亮像素比率（16位）。
    /// </summary>
    private static double CalculateBrightPixelRatio16(byte* data, int width, int height, int strideBytesPerRow, int brightThreshold)
    {
        long totalPixels = (long)width * height;
        long brightCount = Avx2.IsSupported
            ? CalculateBrightPixelCount16Avx2(data, width, height, strideBytesPerRow, brightThreshold)
            : CalculateBrightPixelCount16Scalar(data, width, height, strideBytesPerRow, brightThreshold);

        return brightCount / (double)totalPixels;
    }

    private static long CalculateBrightPixelCount16Scalar(byte* data, int width, int height, int strideBytesPerRow, int threshold)
    {
        long count = 0;
        ushort* ushortPtr = (ushort*)data;
        int stride = strideBytesPerRow / 2;

        for (int y = 0; y < height; y++)
        {
            ushort* row = ushortPtr + (nint)y * stride;
            for (int x = 0; x < width; x++)
            {
                if (row[x] >= threshold) count++;
            }
        }
        return count;
    }

    private static long CalculateBrightPixelCount16Avx2(byte* data, int width, int height, int strideBytesPerRow, int threshold)
    {
        long totalCount = 0;
        ushort* ushortPtr = (ushort*)data;
        int stride = strideBytesPerRow / 2;

        for (int y = 0; y < height; y++)
        {
            ushort* row = ushortPtr + (nint)y * stride;
            int x = 0;

            // 处理16个ushort块
            for (; x <= width - 16; x += 16)
            {
                // 加载16个ushort值（32字节）
                var values = Avx.LoadVector256((byte*)(row + x));
                
                // 对每16个ushort进行比较（这里简化为逐个元素比较）
                for (int i = 0; i < 16; i++)
                {
                    if (row[x + i] >= threshold)
                        totalCount++;
                }
            }

            // 标量部分处理剩余像素
            for (; x < width; x++)
            {
                if (row[x] >= threshold) totalCount++;
            }
        }

        return totalCount;
    }



    /// <summary>
    /// 计算梯度能量（16位，Sobel差分近似）。
    /// </summary>
    private static double CalculateGradientEnergy16(byte* data, int width, int height, int strideBytesPerRow)
    {
        if (width <= 2 || height <= 2) throw new ArgumentException("Width and height must be > 2.");

        long totalPixels = (long)(width - 2) * (height - 2);
        long totalEnergy = CalculateGradientEnergy16Scalar(data, width, height, strideBytesPerRow);

        return totalEnergy / (double)totalPixels;
    }

    private static long CalculateGradientEnergy16Scalar(byte* data, int width, int height, int strideBytesPerRow)
    {
        long totalEnergy = 0;
        ushort* ushortPtr = (ushort*)data;
        int stride = strideBytesPerRow / 2;

        for (int y = 1; y < height - 1; y++)
        {
            ushort* rowPrev = ushortPtr + (nint)(y - 1) * stride;
            ushort* rowCurr = ushortPtr + (nint)y * stride;
            ushort* rowNext = ushortPtr + (nint)(y + 1) * stride;

            for (int x = 1; x < width - 1; x++)
            {
                int gx = rowCurr[x + 1] - rowCurr[x - 1];
                int gy = rowNext[x] - rowPrev[x];
                long energy = (long)gx * gx + (long)gy * gy;
                totalEnergy += energy;
            }
        }

        return totalEnergy;
    }



    #endregion

    #endregion
}

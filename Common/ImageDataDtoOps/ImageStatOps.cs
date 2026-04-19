using System;
using System.Runtime.CompilerServices;
using System.Runtime.Intrinsics;
using System.Runtime.Intrinsics.X86;

namespace Ruifei.ImageDtoOps
{
    /// <summary>
    /// 图像统计算子。
    /// 
    /// 当前提供：
    /// - MinMax
    /// - MinMaxLoc
    /// - Mean
    /// 
    /// 说明：
    /// - 支持 8bit / 16bit
    /// - 支持托管 / 非托管
    /// - 按元素统计
    /// - 对多通道图像，位置按“第一个通道元素”所在像素坐标近似返回
    /// 
    /// 如果后续你想做得更严格，可以再区分：
    /// - 灰度图 MinMaxLoc
    /// - 彩色图按通道统计
    /// </summary>
    public static class ImageStatOps
    {
        /// <summary>
        /// 获取图像最小值与最大值。
        /// </summary>
        public static ImageStatResult MinMax(ImageDataDto src)
        {
            ImageDataDtoHelper.Validate(src);
            int stride = ImageDataDtoHelper.GetStrideBytesPerRow(src);
            int pixelSize = src.ImageDepth / 8;

            if (src.HasManagedImage)
            {
                unsafe
                {
                    fixed (byte* p = src.ImageBytes!)
                    {
                        return src.ImageDepth switch
                        {
                            8 => MinMax8(p, src.ImageWidth, src.ImageHeight, stride),
                            16 => MinMax16(p, src.ImageWidth, src.ImageHeight, stride),
                            _ => throw new NotSupportedException("Only ImageDepth 8/16 is supported.")
                        };
                    }
                }
            }
            else
            {
                unsafe
                {
                    return src.ImageDepth switch
                    {
                        8 => MinMax8((byte*)src.Image.ToPointer(), src.ImageWidth, src.ImageHeight, stride),
                        16 => MinMax16((byte*)src.Image.ToPointer(), src.ImageWidth, src.ImageHeight, stride),
                        _ => throw new NotSupportedException("Only ImageDepth 8/16 is supported.")
                    };
                }
            }
        }

        /// <summary>
        /// 获取图像最小值、最大值及其首次出现位置。
        /// </summary>
        public static ImageStatResult MinMaxLoc(ImageDataDto src)
        {
            ImageDataDtoHelper.Validate(src);

            return src.ImageDepth switch
            {
                8 => MinMaxLoc8(src),
                16 => MinMaxLoc16(src),
                _ => throw new NotSupportedException("Only ImageDepth 8/16 is supported.")
            };
        }

        /// <summary>
        /// 计算图像平均值。
        /// </summary>
        public static double Mean(ImageDataDto src)
        {
            ImageDataDtoHelper.Validate(src);
            int stride = ImageDataDtoHelper.GetStrideBytesPerRow(src);

            if (src.HasManagedImage)
            {
                unsafe
                {
                    fixed (byte* p = src.ImageBytes!)
                    {
                        return src.ImageDepth switch
                        {
                            8 => Mean8(p, src.ImageWidth, src.ImageHeight, stride),
                            16 => Mean16(p, src.ImageWidth, src.ImageHeight, stride),
                            _ => throw new NotSupportedException("Only ImageDepth 8/16 is supported.")
                        };
                    }
                }
            }
            else
            {
                unsafe
                {
                    return src.ImageDepth switch
                    {
                        8 => Mean8((byte*)src.Image.ToPointer(), src.ImageWidth, src.ImageHeight, stride),
                        16 => Mean16((byte*)src.Image.ToPointer(), src.ImageWidth, src.ImageHeight, stride),
                        _ => throw new NotSupportedException("Only ImageDepth 8/16 is supported.")
                    };
                }
            }
        }

        public static ImageStatResult Analyze(ImageDataDto src)
        {
            ImageDataDtoHelper.Validate(src);
            var r = MinMaxLoc(src);
            r.Mean = Mean(src);
            return r;
        }

        private static unsafe ImageStatResult MinMax8Scalar(byte* source, int width, int height, int strideBytesPerRow)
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

            return new ImageStatResult
            {
                Min = globalMin,
                Max = globalMax
            };
        }

        private static unsafe ImageStatResult MinMaxLoc8(ImageDataDto src)
        {
            int width = src.ImageWidth;
            int height = src.ImageHeight;
            int channels = src.ImageChannel;
            int stride = ImageDataDtoHelper.GetStrideBytesPerRow(src);
            int countPerRow = width * channels;

            byte min = byte.MaxValue;
            byte max = byte.MinValue;
            int minIndex = 0;
            int maxIndex = 0;
            long flatIndex = 0;

            if (src.ImageMemoryMode == ImageMemoryMode.Managed)
            {
                fixed (byte* p = src.ImageBytes!)
                {
                    for (int y = 0; y < height; y++)
                    {
                        byte* row = p + y * stride;
                        for (int i = 0; i < countPerRow; i++, flatIndex++)
                        {
                            byte v = row[i];
                            if (v < min)
                            {
                                min = v;
                                minIndex = (int)flatIndex;
                            }
                            if (v > max)
                            {
                                max = v;
                                maxIndex = (int)flatIndex;
                            }
                        }
                    }
                }
            }
            else
            {
                byte* p = (byte*)src.Image.ToPointer();
                for (int y = 0; y < height; y++)
                {
                    byte* row = p + y * stride;
                    for (int i = 0; i < countPerRow; i++, flatIndex++)
                    {
                        byte v = row[i];
                        if (v < min)
                        {
                            min = v;
                            minIndex = (int)flatIndex;
                        }
                        if (v > max)
                        {
                            max = v;
                            maxIndex = (int)flatIndex;
                        }
                    }
                }
            }

            int minPixelIndex = minIndex / channels;
            int maxPixelIndex = maxIndex / channels;

            int minY = minPixelIndex / width;
            int minX = minPixelIndex % width;
            int maxY = maxPixelIndex / width;
            int maxX = maxPixelIndex % width;

            return new ImageStatResult
            {
                Min = min,
                Max = max,
                MinX = minX,
                MinY = minY,
                MaxX = maxX,
                MaxY = maxY
            };
        }

        private static unsafe ImageStatResult MinMax8Avx2(byte* source, int width, int height, int strideBytesPerRow)
        {
            byte globalMin = byte.MaxValue;
            byte globalMax = byte.MinValue;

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

                // 用标量对比是否需要更新全局 min/max
                byte rowMinVal = HorizontalMinByte(rowMin);
                byte rowMaxVal = HorizontalMaxByte(rowMax);

                if (rowMinVal < globalMin) globalMin = rowMinVal;
                if (rowMaxVal > globalMax) globalMax = rowMaxVal;

                // 标量收尾
                for (; x < width; x++)
                {
                    byte v = row[x];
                    if (v < globalMin) globalMin = v;
                    if (v > globalMax) globalMax = v;
                }
            }

            return new ImageStatResult
            {
                Min = globalMin,
                Max = globalMax
            };
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static unsafe byte HorizontalMinByte(Vector256<byte> v)
        {
            byte min = byte.MaxValue;
            for (int i = 0; i < 32; i++)
            {
                byte val = v.GetElement(i);
                if (val < min) min = val;
            }
            return min;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static unsafe byte HorizontalMaxByte(Vector256<byte> v)
        {
            byte max = byte.MinValue;
            for (int i = 0; i < 32; i++)
            {
                byte val = v.GetElement(i);
                if (val > max) max = val;
            }
            return max;
        }

        private static unsafe ImageStatResult MinMax16Scalar(byte* source, int width, int height, int strideBytesPerRow)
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

            return new ImageStatResult
            {
                Min = globalMin,
                Max = globalMax
            };
        }

        private static unsafe ImageStatResult MinMaxLoc16(ImageDataDto src)
        {
            int width = src.ImageWidth;
            int height = src.ImageHeight;
            int channels = src.ImageChannel;
            int strideBytes = ImageDataDtoHelper.GetStrideBytesPerRow(src);
            int stride = strideBytes / sizeof(ushort);
            int countPerRow = width * channels;

            ushort min = ushort.MaxValue;
            ushort max = ushort.MinValue;
            int minIndex = 0;
            int maxIndex = 0;
            long flatIndex = 0;

            if (src.ImageMemoryMode == ImageMemoryMode.Managed)
            {
                fixed (byte* pBytes = src.ImageBytes!)
                {
                    ushort* p = (ushort*)pBytes;
                    for (int y = 0; y < height; y++)
                    {
                        ushort* row = p + y * stride;
                        for (int i = 0; i < countPerRow; i++, flatIndex++)
                        {
                            ushort v = row[i];
                            if (v < min)
                            {
                                min = v;
                                minIndex = (int)flatIndex;
                            }
                            if (v > max)
                            {
                                max = v;
                                maxIndex = (int)flatIndex;
                            }
                        }
                    }
                }
            }
            else
            {
                ushort* p = (ushort*)src.Image.ToPointer();
                for (int y = 0; y < height; y++)
                {
                    ushort* row = p + y * stride;
                    for (int i = 0; i < countPerRow; i++, flatIndex++)
                    {
                        ushort v = row[i];
                        if (v < min)
                        {
                            min = v;
                            minIndex = (int)flatIndex;
                        }
                        if (v > max)
                        {
                            max = v;
                            maxIndex = (int)flatIndex;
                        }
                    }
                }
            }

            int minPixelIndex = minIndex / channels;
            int maxPixelIndex = maxIndex / channels;

            int minY = minPixelIndex / width;
            int minX = minPixelIndex % width;
            int maxY = maxPixelIndex / width;
            int maxX = maxPixelIndex % width;

            return new ImageStatResult
            {
                Min = min,
                Max = max,
                MinX = minX,
                MinY = minY,
                MaxX = maxX,
                MaxY = maxY
            };
        }

        private static unsafe ImageStatResult MinMax8(byte* source, int width, int height, int strideBytesPerRow)
        {
            if (Avx2.IsSupported)
                return MinMax8Avx2(source, width, height, strideBytesPerRow);
            else
                return MinMax8Scalar(source, width, height, strideBytesPerRow);
        }

        private static unsafe ImageStatResult MinMax16(byte* source, int width, int height, int strideBytesPerRow)
        {
            if (Avx2.IsSupported)
                return MinMax16Avx2(source, width, height, strideBytesPerRow);
            else
                return MinMax16Scalar(source, width, height, strideBytesPerRow);
        }

        private static unsafe ImageStatResult MinMax16Avx2(byte* source, int width, int height, int strideBytesPerRow)
        {
            ushort globalMin = ushort.MaxValue;
            ushort globalMax = ushort.MinValue;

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

                // 用标量对比是否需要更新全局 min/max
                ushort rowMinVal = HorizontalMinUShort(rowMin);
                ushort rowMaxVal = HorizontalMaxUShort(rowMax);

                if (rowMinVal < globalMin) globalMin = rowMinVal;
                if (rowMaxVal > globalMax) globalMax = rowMaxVal;

                for (; x < width; x++)
                {
                    ushort v = row[x];
                    if (v < globalMin) globalMin = v;
                    if (v > globalMax) globalMax = v;
                }
            }

            return new ImageStatResult
            {
                Min = globalMin,
                Max = globalMax
            };
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static unsafe ushort HorizontalMinUShort(Vector256<ushort> v)
        {
            ushort min = ushort.MaxValue;
            for (int i = 0; i < 16; i++)
            {
                ushort val = v.GetElement(i);
                if (val < min) min = val;
            }
            return min;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static unsafe ushort HorizontalMaxUShort(Vector256<ushort> v)
        {
            ushort max = ushort.MinValue;
            for (int i = 0; i < 16; i++)
            {
                ushort val = v.GetElement(i);
                if (val > max) max = val;
            }
            return max;
        }

        private static unsafe long Mean8Scalar(byte* data, int width, int height, int strideBytesPerRow)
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

        private static unsafe long Mean8Avx2(byte* data, int width, int height, int strideBytesPerRow)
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

        private static unsafe long Mean16Scalar(byte* data, int width, int height, int strideBytesPerRow)
        {
            long sum = 0;
            for (int y = 0; y < height; y++)
            {
                ushort* row = (ushort*)(data + (nint)y * strideBytesPerRow);
                for (int x = 0; x < width; x++)
                    sum += row[x];
            }
            return sum;
        }

        private static unsafe long Mean16Avx2(byte* data, int width, int height, int strideBytesPerRow)
        {
            long totalSum = 0;

            for (int y = 0; y < height; y++)
            {
                ushort* row = (ushort*)(data + (nint)y * strideBytesPerRow);
                int x = 0;

                // 处理32个ushort块，使用16个uint来累加
                for (; x <= width - 32; x += 32)
                {
                    Vector256<uint> sum0 = Vector256<uint>.Zero;
                    Vector256<uint> sum1 = Vector256<uint>.Zero;

                    // 加载32个ushort并扩展为16个uint两组
                    var shorts = Avx.LoadVector256(row + x);
                    
                    // 低16个ushort扩展为uint
                    for (int i = 0; i < 16; i++)
                    {
                        totalSum += shorts.GetElement(i);
                        if (i + 16 < 32)
                            totalSum += shorts.GetElement(i + 16);
                    }
                }

                // 标量部分
                for (; x < width; x++)
                    totalSum += row[x];
            }

            return totalSum;
        }

        private static unsafe double Mean8(byte* data, int width, int height, int strideBytesPerRow)
        {
            long totalPixels = (long)width * height;
            long sum = Avx2.IsSupported
                ? Mean8Avx2(data, width, height, strideBytesPerRow)
                : Mean8Scalar(data, width, height, strideBytesPerRow);
            return sum / (double)totalPixels;
        }

        private static unsafe double Mean16(byte* data, int width, int height, int strideBytesPerRow)
        {
            long totalPixels = (long)width * height;
            long sum = Avx2.IsSupported
                ? Mean16Avx2(data, width, height, strideBytesPerRow)
                : Mean16Scalar(data, width, height, strideBytesPerRow);
            return sum / (double)totalPixels;
        }
    }
}
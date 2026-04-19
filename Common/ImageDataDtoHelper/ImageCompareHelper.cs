using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

public static unsafe class ImageCompareHelper
{
    /// <summary>
    /// 比较两张图像的主图像数据，输出逐像素/整体数值差异统计。
    /// 要求宽高、通道数、位深一致。
    /// 支持托管 byte[] 与非托管 IntPtr。
    /// </summary>
    public static ImageCompareResult Compare(
        ImageDataDto left,
        ImageDataDto right,
        ImageCompareOptions? options = null)
    {
        if (left == null) throw new ArgumentNullException(nameof(left));
        if (right == null) throw new ArgumentNullException(nameof(right));

        options ??= new ImageCompareOptions();

        left.ValidateBasic();
        right.ValidateBasic();

        ValidateSameSpec(left, right);

        return ExecuteOnImageBuffers(left, right, (leftBase, rightBase) =>
        {
            return left.ImageDepth switch
            {
                8 => Compare8(left, right, (byte*)leftBase, (byte*)rightBase, options),
                16 => Compare16(left, right, (ushort*)leftBase, (ushort*)rightBase, options),
                _ => throw new NotSupportedException("Only 8-bit and 16-bit image depth are supported.")
            };
        });
    }

    /// <summary>
    /// 构建 8bit 差异图：
    /// diff(x,y,c) = clamp(|A-B| * scale, 0, 255)
    /// </summary>
    public static ImageDataDto BuildAbsDiffImage8(
        ImageDataDto left,
        ImageDataDto right,
        double scale = 1.0,
        bool enableFinalizerFallback = true)
    {
        if (left == null) throw new ArgumentNullException(nameof(left));
        if (right == null) throw new ArgumentNullException(nameof(right));
        if (scale <= 0) throw new ArgumentOutOfRangeException(nameof(scale), "scale must be > 0.");

        left.ValidateBasic();
        right.ValidateBasic();

        ValidateSameSpec(left, right);

        int width = left.ImageWidth;
        int height = left.ImageHeight;
        int channel = left.ImageChannel;
        int dstStride = checked(width * channel);
        int dstSize = checked(dstStride * height);

        var dst = new ImageDataDto(enableFinalizerFallback)
        {
            ImageWidth = width,
            ImageHeight = height,
            ImageChannel = channel,
            ImageDepth = 8,
            RealDepth = 8,
            StrideBytesPerRow = dstStride,
            ImageMemoryMode = ImageMemoryMode.Owned,
            Image = (IntPtr)NativeMemory.Alloc((nuint)dstSize),
            Alpha = IntPtr.Zero,
            AlphaBytes = null,
            AlphaMemoryMode = ImageMemoryMode.None
        };

        try
        {
            ExecuteOnImageBuffers(left, right, (leftBase, rightBase) =>
            {
                byte* pDst = (byte*)dst.Image;

                if (left.ImageDepth == 8)
                {
                    BuildAbsDiffImage8_For8Bit(
                        left, right,
                        (byte*)leftBase, (byte*)rightBase,
                        pDst, scale);
                }
                else if (left.ImageDepth == 16)
                {
                    BuildAbsDiffImage8_For16Bit(
                        left, right,
                        (ushort*)leftBase, (ushort*)rightBase,
                        pDst, scale);
                }
                else
                {
                    throw new NotSupportedException("Only 8-bit and 16-bit image depth are supported.");
                }

                return 0;
            });

            return dst;
        }
        catch
        {
            dst.Dispose();
            throw;
        }
    }

    private static void ValidateSameSpec(ImageDataDto left, ImageDataDto right)
    {
        if (left.ImageWidth != right.ImageWidth)
            throw new InvalidOperationException("ImageWidth is not equal.");

        if (left.ImageHeight != right.ImageHeight)
            throw new InvalidOperationException("ImageHeight is not equal.");

        if (left.ImageChannel != right.ImageChannel)
            throw new InvalidOperationException("ImageChannel is not equal.");

        if (left.ImageDepth != right.ImageDepth)
            throw new InvalidOperationException("ImageDepth is not equal.");
    }

    private static TResult ExecuteOnImageBuffers<TResult>(
        ImageDataDto left,
        ImageDataDto right,
        Func<IntPtr, IntPtr, TResult> action)
    {
        if (action == null) throw new ArgumentNullException(nameof(action));

        if (left.HasUnmanagedImage && right.HasUnmanagedImage)
        {
            return action(left.Image, right.Image);
        }

        if (left.HasManagedImage && right.HasManagedImage)
        {
            fixed (byte* pLeft = left.ImageBytes!)
            fixed (byte* pRight = right.ImageBytes!)
            {
                return action((IntPtr)pLeft, (IntPtr)pRight);
            }
        }

        if (left.HasUnmanagedImage && right.HasManagedImage)
        {
            fixed (byte* pRight = right.ImageBytes!)
            {
                return action(left.Image, (IntPtr)pRight);
            }
        }

        if (left.HasManagedImage && right.HasUnmanagedImage)
        {
            fixed (byte* pLeft = left.ImageBytes!)
            {
                return action((IntPtr)pLeft, right.Image);
            }
        }

        throw new InvalidOperationException("Image buffers are invalid.");
    }

    private static ImageCompareResult Compare8(
        ImageDataDto left,
        ImageDataDto right,
        byte* pLeftBase,
        byte* pRightBase,
        ImageCompareOptions options)
    {
        int width = left.ImageWidth;
        int height = left.ImageHeight;
        int channel = left.ImageChannel;
        int strideLeft = left.GetStrideBytesPerRow();
        int strideRight = right.GetStrideBytesPerRow();

        var result = new ImageCompareResult
        {
            Width = width,
            Height = height,
            Channel = channel,
            Depth = 8,
            PixelCount = (long)width * height,
            SampleCount = (long)width * height * channel,
            MinAbsDiff = int.MaxValue
        };

        var topPoints = options.TopN > 0 ? new List<ImageDiffPoint>(options.TopN + 1) : null;

        for (int y = 0; y < height; y++)
        {
            byte* rowLeft = pLeftBase + (long)y * strideLeft;
            byte* rowRight = pRightBase + (long)y * strideRight;

            for (int x = 0; x < width; x++)
            {
                bool pixelEqual = true;
                int pixelBase = x * channel;

                for (int c = 0; c < channel; c++)
                {
                    int idx = pixelBase + c;

                    int lv = rowLeft[idx];
                    int rv = rowRight[idx];
                    int signedDiff = lv - rv;
                    int absDiff = signedDiff >= 0 ? signedDiff : -signedDiff;

                    if (absDiff != 0)
                        pixelEqual = false;

                    AccumulateSample(result, signedDiff, absDiff);

                    if (topPoints != null && topPoints.Count >= 0)
                    {
                        TryAddTopDiffPoint(
                            topPoints,
                            options.TopN,
                            x, y, c,
                            lv, rv,
                            signedDiff, absDiff);
                    }
                }

                if (pixelEqual)
                    result.EqualPixelCount++;
                else
                    result.DifferentPixelCount++;
            }
        }

        FinalizeResult(result, topPoints);
        return result;
    }

    private static ImageCompareResult Compare16(
        ImageDataDto left,
        ImageDataDto right,
        ushort* pLeftBase,
        ushort* pRightBase,
        ImageCompareOptions options)
    {
        int width = left.ImageWidth;
        int height = left.ImageHeight;
        int channel = left.ImageChannel;
        int strideLeftBytes = left.GetStrideBytesPerRow();
        int strideRightBytes = right.GetStrideBytesPerRow();

        var result = new ImageCompareResult
        {
            Width = width,
            Height = height,
            Channel = channel,
            Depth = 16,
            PixelCount = (long)width * height,
            SampleCount = (long)width * height * channel,
            MinAbsDiff = int.MaxValue
        };

        var topPoints = options.TopN > 0 ? new List<ImageDiffPoint>(options.TopN + 1) : null;

        for (int y = 0; y < height; y++)
        {
            ushort* rowLeft = (ushort*)((byte*)pLeftBase + (long)y * strideLeftBytes);
            ushort* rowRight = (ushort*)((byte*)pRightBase + (long)y * strideRightBytes);

            for (int x = 0; x < width; x++)
            {
                bool pixelEqual = true;
                int pixelBase = x * channel;

                for (int c = 0; c < channel; c++)
                {
                    int idx = pixelBase + c;

                    int lv = rowLeft[idx];
                    int rv = rowRight[idx];
                    int signedDiff = lv - rv;
                    int absDiff = signedDiff >= 0 ? signedDiff : -signedDiff;

                    if (absDiff != 0)
                        pixelEqual = false;

                    AccumulateSample(result, signedDiff, absDiff);

                    if (topPoints != null)
                    {
                        TryAddTopDiffPoint(
                            topPoints,
                            options.TopN,
                            x, y, c,
                            lv, rv,
                            signedDiff, absDiff);
                    }
                }

                if (pixelEqual)
                    result.EqualPixelCount++;
                else
                    result.DifferentPixelCount++;
            }
        }

        FinalizeResult(result, topPoints);
        return result;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void AccumulateSample(ImageCompareResult result, int signedDiff, int absDiff)
    {
        if (absDiff < result.MinAbsDiff)
            result.MinAbsDiff = absDiff;

        if (absDiff > result.MaxAbsDiff)
            result.MaxAbsDiff = absDiff;

        result.SumAbsDiff += absDiff;
        result.SumSquaredDiff += (double)absDiff * absDiff;

        if (absDiff > 0) result.DiffOver0Count++;
        if (absDiff > 1) result.DiffOver1Count++;
        if (absDiff > 2) result.DiffOver2Count++;
        if (absDiff > 5) result.DiffOver5Count++;
        if (absDiff > 10) result.DiffOver10Count++;
        if (absDiff > 20) result.DiffOver20Count++;
        if (absDiff > 50) result.DiffOver50Count++;
        if (absDiff > 100) result.DiffOver100Count++;

        if (signedDiff > 0)
            result.LeftGreaterCount++;
        else if (signedDiff < 0)
            result.LeftLessCount++;
        else
            result.EqualSampleCount++;
    }

    private static void FinalizeResult(ImageCompareResult result, List<ImageDiffPoint>? topPoints)
    {
        if (result.SampleCount == 0)
            result.MinAbsDiff = 0;
        else if (result.MinAbsDiff == int.MaxValue)
            result.MinAbsDiff = 0;

        if (topPoints != null && topPoints.Count > 0)
        {
            topPoints.Sort(static (a, b) =>
            {
                int cmp = b.AbsDiff.CompareTo(a.AbsDiff);
                if (cmp != 0) return cmp;

                cmp = a.Y.CompareTo(b.Y);
                if (cmp != 0) return cmp;

                cmp = a.X.CompareTo(b.X);
                if (cmp != 0) return cmp;

                return a.ChannelIndex.CompareTo(b.ChannelIndex);
            });

            result.TopDiffPoints.AddRange(topPoints);
        }
    }

    private static void TryAddTopDiffPoint(
        List<ImageDiffPoint> topPoints,
        int topN,
        int x,
        int y,
        int channelIndex,
        int leftValue,
        int rightValue,
        int signedDiff,
        int absDiff)
    {
        if (topN <= 0)
            return;

        if (topPoints.Count < topN)
        {
            topPoints.Add(new ImageDiffPoint
            {
                X = x,
                Y = y,
                ChannelIndex = channelIndex,
                LeftValue = leftValue,
                RightValue = rightValue,
                SignedDiff = signedDiff,
                AbsDiff = absDiff
            });
            return;
        }

        int minIndex = 0;
        int minAbs = topPoints[0].AbsDiff;

        for (int i = 1; i < topPoints.Count; i++)
        {
            if (topPoints[i].AbsDiff < minAbs)
            {
                minAbs = topPoints[i].AbsDiff;
                minIndex = i;
            }
        }

        if (absDiff <= minAbs)
            return;

        topPoints[minIndex] = new ImageDiffPoint
        {
            X = x,
            Y = y,
            ChannelIndex = channelIndex,
            LeftValue = leftValue,
            RightValue = rightValue,
            SignedDiff = signedDiff,
            AbsDiff = absDiff
        };
    }

    private static void BuildAbsDiffImage8_For8Bit(
        ImageDataDto left,
        ImageDataDto right,
        byte* pLeftBase,
        byte* pRightBase,
        byte* pDstBase,
        double scale)
    {
        int width = left.ImageWidth;
        int height = left.ImageHeight;
        int channel = left.ImageChannel;
        int strideLeft = left.GetStrideBytesPerRow();
        int strideRight = right.GetStrideBytesPerRow();
        int dstStride = width * channel;

        for (int y = 0; y < height; y++)
        {
            byte* rowLeft = pLeftBase + (long)y * strideLeft;
            byte* rowRight = pRightBase + (long)y * strideRight;
            byte* rowDst = pDstBase + (long)y * dstStride;

            int rowBytes = width * channel;
            for (int i = 0; i < rowBytes; i++)
            {
                int diff = rowLeft[i] - rowRight[i];
                if (diff < 0) diff = -diff;

                int v = (int)Math.Round(diff * scale);
                if (v > 255) v = 255;

                rowDst[i] = (byte)v;
            }
        }
    }

    private static void BuildAbsDiffImage8_For16Bit(
        ImageDataDto left,
        ImageDataDto right,
        ushort* pLeftBase,
        ushort* pRightBase,
        byte* pDstBase,
        double scale)
    {
        int width = left.ImageWidth;
        int height = left.ImageHeight;
        int channel = left.ImageChannel;
        int strideLeftBytes = left.GetStrideBytesPerRow();
        int strideRightBytes = right.GetStrideBytesPerRow();
        int dstStride = width * channel;

        for (int y = 0; y < height; y++)
        {
            ushort* rowLeft = (ushort*)((byte*)pLeftBase + (long)y * strideLeftBytes);
            ushort* rowRight = (ushort*)((byte*)pRightBase + (long)y * strideRightBytes);
            byte* rowDst = pDstBase + (long)y * dstStride;

            int rowSamples = width * channel;
            for (int i = 0; i < rowSamples; i++)
            {
                int diff = rowLeft[i] - rowRight[i];
                if (diff < 0) diff = -diff;

                int v = (int)Math.Round(diff * scale);
                if (v > 255) v = 255;

                rowDst[i] = (byte)v;
            }
        }
    }
}
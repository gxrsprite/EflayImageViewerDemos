using System;
using System.Collections.Generic;

public sealed class ImageDiffPoint
{
    /// <summary>
    /// X 坐标
    /// </summary>
    public int X { get; set; }

    /// <summary>
    /// Y 坐标
    /// </summary>
    public int Y { get; set; }

    /// <summary>
    /// 通道索引
    /// </summary>
    public int ChannelIndex { get; set; }

    /// <summary>
    /// 左图像素值
    /// </summary>
    public int LeftValue { get; set; }

    /// <summary>
    /// 右图像素值
    /// </summary>
    public int RightValue { get; set; }

    /// <summary>
    /// LeftValue - RightValue
    /// </summary>
    public int SignedDiff { get; set; }

    /// <summary>
    /// |LeftValue - RightValue|
    /// </summary>
    public int AbsDiff { get; set; }

    public override string ToString()
    {
        return $"(X={X}, Y={Y}, C={ChannelIndex}) Left={LeftValue}, Right={RightValue}, SignedDiff={SignedDiff}, AbsDiff={AbsDiff}";
    }
}

public sealed class ImageCompareResult
{
    /// <summary>
    /// 宽度
    /// </summary>
    public int Width { get; set; }

    /// <summary>
    /// 高度
    /// </summary>
    public int Height { get; set; }

    /// <summary>
    /// 通道数
    /// </summary>
    public int Channel { get; set; }

    /// <summary>
    /// 位深，8/16
    /// </summary>
    public int Depth { get; set; }

    /// <summary>
    /// 总像素数（按像素计，不按通道元素计）
    /// </summary>
    public long PixelCount { get; set; }

    /// <summary>
    /// 总样本数（像素数 * 通道数）
    /// </summary>
    public long SampleCount { get; set; }

    /// <summary>
    /// 完全相同的像素数量
    /// 一个像素只要任一通道不同，就算不同像素
    /// </summary>
    public long EqualPixelCount { get; set; }

    /// <summary>
    /// 不同像素数量
    /// </summary>
    public long DifferentPixelCount { get; set; }

    /// <summary>
    /// 不同像素比例
    /// </summary>
    public double DifferentPixelRatio =>
        PixelCount == 0 ? 0 : (double)DifferentPixelCount / PixelCount;

    /// <summary>
    /// 完全一致
    /// </summary>
    public bool IsExactlyEqual => DifferentPixelCount == 0;

    /// <summary>
    /// 最小绝对差（按样本/通道元素）
    /// </summary>
    public int MinAbsDiff { get; set; }

    /// <summary>
    /// 最大绝对差（按样本/通道元素）
    /// </summary>
    public int MaxAbsDiff { get; set; }

    /// <summary>
    /// 绝对差总和
    /// </summary>
    public double SumAbsDiff { get; set; }

    /// <summary>
    /// 平均绝对误差 MAE
    /// </summary>
    public double MeanAbsDiff =>
        SampleCount == 0 ? 0 : SumAbsDiff / SampleCount;

    /// <summary>
    /// 平方误差总和
    /// </summary>
    public double SumSquaredDiff { get; set; }

    /// <summary>
    /// MSE
    /// </summary>
    public double MSE =>
        SampleCount == 0 ? 0 : SumSquaredDiff / SampleCount;

    /// <summary>
    /// RMSE
    /// </summary>
    public double RMSE => Math.Sqrt(MSE);

    /// <summary>
    /// 差异 > 0 的样本数
    /// </summary>
    public long DiffOver0Count { get; set; }

    public long DiffOver1Count { get; set; }
    public long DiffOver2Count { get; set; }
    public long DiffOver5Count { get; set; }
    public long DiffOver10Count { get; set; }
    public long DiffOver20Count { get; set; }
    public long DiffOver50Count { get; set; }
    public long DiffOver100Count { get; set; }

    public double DiffOver0Ratio => SampleCount == 0 ? 0 : (double)DiffOver0Count / SampleCount;
    public double DiffOver1Ratio => SampleCount == 0 ? 0 : (double)DiffOver1Count / SampleCount;
    public double DiffOver2Ratio => SampleCount == 0 ? 0 : (double)DiffOver2Count / SampleCount;
    public double DiffOver5Ratio => SampleCount == 0 ? 0 : (double)DiffOver5Count / SampleCount;
    public double DiffOver10Ratio => SampleCount == 0 ? 0 : (double)DiffOver10Count / SampleCount;
    public double DiffOver20Ratio => SampleCount == 0 ? 0 : (double)DiffOver20Count / SampleCount;
    public double DiffOver50Ratio => SampleCount == 0 ? 0 : (double)DiffOver50Count / SampleCount;
    public double DiffOver100Ratio => SampleCount == 0 ? 0 : (double)DiffOver100Count / SampleCount;

    /// <summary>
    /// left > right 的样本数
    /// </summary>
    public long LeftGreaterCount { get; set; }

    /// <summary>
    /// left < right 的样本数
    /// </summary>
    public long LeftLessCount { get; set; }

    /// <summary>
    /// left == right 的样本数
    /// </summary>
    public long EqualSampleCount { get; set; }

    public double LeftGreaterRatio => SampleCount == 0 ? 0 : (double)LeftGreaterCount / SampleCount;
    public double LeftLessRatio => SampleCount == 0 ? 0 : (double)LeftLessCount / SampleCount;
    public double EqualSampleRatio => SampleCount == 0 ? 0 : (double)EqualSampleCount / SampleCount;

    /// <summary>
    /// 最大差异点列表，按 AbsDiff 从大到小排序
    /// </summary>
    public List<ImageDiffPoint> TopDiffPoints { get; } = new();

    public override string ToString()
    {
        return
            $"Width={Width}, Height={Height}, Channel={Channel}, Depth={Depth}, " +
            $"PixelCount={PixelCount}, SampleCount={SampleCount}, " +
            $"DifferentPixelCount={DifferentPixelCount}, DifferentPixelRatio={DifferentPixelRatio:P6}, " +
            $"MinAbsDiff={MinAbsDiff}, MaxAbsDiff={MaxAbsDiff}, " +
            $"MAE={MeanAbsDiff:F6}, MSE={MSE:F6}, RMSE={RMSE:F6}, " +
            $"LeftGreater={LeftGreaterRatio:P6}, LeftLess={LeftLessRatio:P6}, Equal={EqualSampleRatio:P6}, " +
            $"Diff>0={DiffOver0Ratio:P6}, Diff>1={DiffOver1Ratio:P6}, Diff>2={DiffOver2Ratio:P6}, " +
            $"Diff>5={DiffOver5Ratio:P6}, Diff>10={DiffOver10Ratio:P6}, Diff>20={DiffOver20Ratio:P6}, " +
            $"Diff>50={DiffOver50Ratio:P6}, Diff>100={DiffOver100Ratio:P6}";
    }
}

public sealed class ImageCompareOptions
{
    /// <summary>
    /// 最大差异点 TopN。
    /// 小于等于 0 表示不记录。
    /// </summary>
    public int TopN { get; set; } = 10;
}
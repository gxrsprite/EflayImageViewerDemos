namespace Ruifei.ImageDtoOps;

/// <summary>
/// 阈值处理类型，语义与 OpenCV threshold 基本一致。
/// </summary>
public enum ThresholdType
{
    /// <summary>
    /// src > threshold ? maxValue : 0
    /// </summary>
    Binary = 0,

    /// <summary>
    /// src > threshold ? 0 : maxValue
    /// </summary>
    BinaryInv = 1,

    /// <summary>
    /// src > threshold ? threshold : src
    /// </summary>
    Truncate = 2,

    /// <summary>
    /// src > threshold ? src : 0
    /// </summary>
    ToZero = 3,

    /// <summary>
    /// src > threshold ? 0 : src
    /// </summary>
    ToZeroInv = 4
}
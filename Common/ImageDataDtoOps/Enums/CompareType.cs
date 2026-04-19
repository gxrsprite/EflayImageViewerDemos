namespace Ruifei.ImageDtoOps;

/// <summary>
/// 图像逐元素比较类型。
/// 输出为掩码图：
/// - 8bit  => 0 / 255
/// - 16bit => 0 / 65535
/// </summary>
public enum CompareType
{
    Greater = 0,
    GreaterOrEqual = 1,
    Less = 2,
    LessOrEqual = 3,
    Equal = 4,
    NotEqual = 5
}
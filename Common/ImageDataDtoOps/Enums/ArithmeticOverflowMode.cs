namespace Ruifei.ImageDtoOps;

/// <summary>
/// 算术运算的结果溢出处理模式。
/// </summary>
public enum ArithmeticOverflowMode
{
    /// <summary>
    /// 饱和裁剪。
    /// 例如：
    /// - 8bit: 小于 0 变 0，大于 255 变 255
    /// - 16bit: 小于 0 变 0，大于 65535 变 65535
    /// </summary>
    Saturate = 0,

    /// <summary>
    /// 环绕。
    /// 例如 byte 的 255 + 1 = 0。
    /// 当前暂未实现，如需可后续补。
    /// </summary>
    Wrap = 1
}
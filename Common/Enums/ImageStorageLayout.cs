public enum ImageStorageLayout
{
    Unknown = 0,
    /// <summary>
    /// 交错
    /// </summary>
    Interleaved = 1,
    /// <summary>
    /// 平面
    /// </summary>
    Planar = 2
}

public enum ImageAlphaMode
{
    None = 0,

    /// <summary>
    /// Alpha 为独立平面，固定 8bit
    /// </summary>
    SeparatePlane8Bit = 1,

    /// <summary>
    /// Alpha 已经交错在主图数据里，例如 RGBA/BGRA
    /// </summary>
    Interleaved = 2
}
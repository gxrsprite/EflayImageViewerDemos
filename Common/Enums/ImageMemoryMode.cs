public enum ImageMemoryMode
{
    None = 0,

    /// <summary>
    /// 数据在 NativeMemory / 非托管内存中，且由当前 DTO 负责释放
    /// </summary>
    Owned = 1,

    /// <summary>
    /// 数据在非托管内存中，但只是借用，不负责释放
    /// </summary>
    Borrowed = 2,

    /// <summary>
    /// 数据在托管 byte[] 中
    /// </summary>
    Managed = 3
}
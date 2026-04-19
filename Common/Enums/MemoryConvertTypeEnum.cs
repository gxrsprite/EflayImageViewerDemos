public enum MemoryConvertType
{
    /// <summary>
    /// 和输入一致，默认
    /// </summary>
    AsSame,
    /// <summary>
    /// 创建新的Dto时使用非托管
    /// </summary>
    ToUnmanaged,
    /// <summary>
    /// 创建新的Dto时使用托管代码
    /// </summary>
    ToManaged
}


public class GetRegionRequest
{
    public Guid ImageId { get; set; } = Guid.Empty;

    public int CenterX { get; set; }
    public int CenterY { get; set; }

    /// <summary>
    /// 请求的宽度
    /// </summary>
    public int Width { get; set; }
    /// <summary>
    /// 请求的高度
    /// </summary>
    public int Height { get; set; }

    public float Scale { get; set; } = 1f;

    /// <summary>
    /// 顺时针旋转 0/90/180/270
    /// </summary>
    public int Rotation { get; set; } = 0;

    public bool FlipX { get; set; }
    public bool FlipY { get; set; }
    /// <summary>
    /// 是否启用归一化拉伸
    /// </summary>
    public bool EnableNormalize { get; set; }

    public double Contrast { get; set; }
    public double Brightness { get; set; }
    public string PseudoColor { get; set; } = string.Empty;
}

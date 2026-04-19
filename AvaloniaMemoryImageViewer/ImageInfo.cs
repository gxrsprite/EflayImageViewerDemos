namespace AvaloniaMemoryImageViewer;

public class ImageInfo
{
    public int imageHeight { get; set; }

    public int imageWidth { get; set; }

    public int imageDepth { get; set; }

    public int realDepth { get; set; }

    public int imageChannel { get; set; }
    
    /// <summary>
    /// 扫描方向，L2R表示从左往右，R2L表示从右往左，为空表示未知
    /// </summary>
    public ScanDirection? ScanDirection { get; set; }
    /// <summary>
    /// 光路
    /// </summary>
    public LightRoadType? LightRoadType { get; set; }

    /// <summary>
    /// 是否转置，也就是逆时针转过90度
    /// </summary>
    public bool? Transpose { get; set; }
}

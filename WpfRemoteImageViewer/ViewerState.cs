using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace WpfRemoteImageViewer;

public class ViewerState
{
    public double Scale { get; set; } = 1.0;

    /// <summary>
    /// 原图坐标系下的中心点
    /// </summary>
    public double CenterX { get; set; }

    /// <summary>
    /// 原图坐标系下的中心点
    /// </summary>
    public double CenterY { get; set; }

    public int ViewWidth { get; set; }
    public int ViewHeight { get; set; }

    public int BufferWidth { get; set; }
    public int BufferHeight { get; set; }

    /// <summary>
    /// 顺时针旋转 0/90/180/270
    /// </summary>
    public int Rotation { get; set; }

    public bool FlipX { get; set; }
    public bool FlipY { get; set; }

    public bool EnableNormalize { get; set; }

    public string PseudoColor { get; set; } = string.Empty;

    /// <summary>
    /// 亮度调整 (-100 ~ 100)
    /// </summary>
    public double Brightness { get; set; }

    /// <summary>
    /// 对比度调整 (-100 ~ 100)
    /// </summary>
    public double Contrast { get; set; }
    
}

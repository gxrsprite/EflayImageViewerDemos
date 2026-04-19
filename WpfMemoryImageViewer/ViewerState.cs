using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace WpfMemoryImageViewer;

public class ViewerState
{
    /// <summary>
    /// 缩放倍数
    /// </summary>
    public float Scale { get; set; } = 1.0f;

    /// <summary>
    /// 原图坐标系下的中心点X
    /// </summary>
    public int CenterX { get; set; }

    /// <summary>
    /// 原图坐标系下的中心点Y
    /// </summary>
    public int CenterY { get; set; }

    /// <summary>
    /// 视图宽度（像素）
    /// </summary>
    public int ViewWidth { get; set; }

    /// <summary>
    /// 视图高度（像素）
    /// </summary>
    public int ViewHeight { get; set; }

    /// <summary>
    /// 缓冲区宽度
    /// </summary>
    public int BufferWidth { get; set; }

    /// <summary>
    /// 缓冲区高度
    /// </summary>
    public int BufferHeight { get; set; }

    /// <summary>
    /// 顺时针旋转 0/90/180/270
    /// </summary>
    public int Rotation { get; set; }

    /// <summary>
    /// 水平翻转
    /// </summary>
    public bool FlipX { get; set; }

    /// <summary>
    /// 垂直翻转
    /// </summary>
    public bool FlipY { get; set; }

    /// <summary>
    /// 是否启用归一化
    /// </summary>
    public bool EnableNormalize { get; set; }

    /// <summary>
    /// 原图总宽度
    /// </summary>
    public int ImageWidth { get; set; }

    /// <summary>
    /// 原图总高度
    /// </summary>
    public int ImageHeight { get; set; }

    /// <summary>
    /// 亮度调整 (-100 ~ 100)
    /// </summary>
    public double Brightness { get; set; }

    /// <summary>
    /// 对比度调整 (-100 ~ 100)
    /// </summary>
    public double Contrast { get; set; }
}
using System;
using System.Collections.Generic;

namespace YWTK.ImageDtoOps
{
    /// <summary>
    /// 连通域连通方式
    /// </summary>
    public enum Connectivity
    {
        Connectivity4 = 4,
        Connectivity8 = 8
    }

    /// <summary>
    /// 连通域统计信息
    /// </summary>
    public sealed class ConnectedComponentStat
    {
        public int Label { get; set; }

        /// <summary>
        /// 外接矩形左上角 X
        /// </summary>
        public int Left { get; set; }

        /// <summary>
        /// 外接矩形左上角 Y
        /// </summary>
        public int Top { get; set; }

        /// <summary>
        /// 外接矩形宽度
        /// </summary>
        public int Width { get; set; }

        /// <summary>
        /// 外接矩形高度
        /// </summary>
        public int Height { get; set; }

        /// <summary>
        /// 像素面积（前景像素数量）
        /// </summary>
        public int Area { get; set; }

        /// <summary>
        /// 质心 X
        /// </summary>
        public double CentroidX { get; set; }

        /// <summary>
        /// 质心 Y
        /// </summary>
        public double CentroidY { get; set; }

        public IntRect ToRect() => new IntRect(Left, Top, Width, Height);
    }

    /// <summary>
    /// 连通域结果
    /// </summary>
    public sealed class ConnectedComponentsResult
    {
        /// <summary>
        /// 标签图，大小为 width * height。
        /// 0 表示背景，1..N 表示前景连通域标签。
        /// </summary>
        public int[] Labels { get; set; } = Array.Empty<int>();

        /// <summary>
        /// 图像宽度
        /// </summary>
        public int Width { get; set; }

        /// <summary>
        /// 图像高度
        /// </summary>
        public int Height { get; set; }

        /// <summary>
        /// 标签总数（包含背景标签 0）
        /// 即前景连通域数量 = LabelCount - 1
        /// </summary>
        public int LabelCount { get; set; }

        /// <summary>
        /// 连通域统计信息，通常不包含背景
        /// </summary>
        public List<ConnectedComponentStat> Stats { get; set; } = new();
    }
}
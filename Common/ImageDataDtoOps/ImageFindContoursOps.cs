using System;
using System.Collections.Generic;

namespace YWTK.ImageDtoOps
{
    /// <summary>
    /// 纯 C# 简化版 FindContours。
    ///
    /// 当前版本特点：
    /// - 只支持 8bit 单通道二值图
    /// - 非 0 视为前景
    /// - 基于连通域先分组，再提取边界像素
    /// - 默认只返回外轮廓
    /// - 输出点集为边界像素集合，按扫描顺序收集
    ///
    /// 说明：
    /// - 这不是 OpenCV Suzuki-Abe 完整复刻
    /// - 但工程上已经足够支持很多统计、筛选、外接框任务
    /// </summary>
    public static class ImageFindContoursOps
    {
        /// <summary>
        /// 查找外轮廓。
        /// 每个连通域返回一个轮廓点集。
        /// </summary>
        public static List<List<IntPoint>> FindContours(
            ImageDataDto src,
            Connectivity connectivity = Connectivity.Connectivity8)
        {
            var cc = ImageConnectedComponentsOps.ConnectedComponentsWithStats(src, connectivity);
            return FindContoursFromLabels(cc, connectivity);
        }

        /// <summary>
        /// 从连通域标签结果中提取轮廓点集。
        /// </summary>
        public static List<List<IntPoint>> FindContoursFromLabels(
            ConnectedComponentsResult cc,
            Connectivity connectivity = Connectivity.Connectivity8)
        {
            if (cc == null) throw new ArgumentNullException(nameof(cc));
            if (cc.Labels == null) throw new ArgumentException("Labels is null.", nameof(cc));
            if (cc.Width <= 0 || cc.Height <= 0) throw new ArgumentException("Invalid width/height.", nameof(cc));

            int width = cc.Width;
            int height = cc.Height;
            int[] labels = cc.Labels;

            var result = new List<List<IntPoint>>(Math.Max(0, cc.LabelCount - 1));

            for (int label = 1; label < cc.LabelCount; label++)
            {
                var contour = new List<IntPoint>();

                for (int y = 0; y < height; y++)
                {
                    int row = y * width;

                    for (int x = 0; x < width; x++)
                    {
                        int idx = row + x;
                        if (labels[idx] != label)
                            continue;

                        if (IsBoundaryPixel(labels, width, height, x, y, label, connectivity))
                        {
                            contour.Add(new IntPoint(x, y));
                        }
                    }
                }

                if (contour.Count > 0)
                    result.Add(contour);
            }

            return result;
        }

        private static bool IsBoundaryPixel(
            int[] labels,
            int width,
            int height,
            int x,
            int y,
            int label,
            Connectivity connectivity)
        {
            if (connectivity == Connectivity.Connectivity4)
            {
                return HasDifferentNeighbor4(labels, width, height, x, y, label);
            }

            return HasDifferentNeighbor8(labels, width, height, x, y, label);
        }

        private static bool HasDifferentNeighbor4(
            int[] labels,
            int width,
            int height,
            int x,
            int y,
            int label)
        {
            static bool Different(int[] labels, int width, int height, int x, int y, int label)
            {
                if ((uint)x >= (uint)width || (uint)y >= (uint)height)
                    return true;

                return labels[y * width + x] != label;
            }

            return Different(labels, width, height, x, y - 1, label)
                || Different(labels, width, height, x - 1, y, label)
                || Different(labels, width, height, x + 1, y, label)
                || Different(labels, width, height, x, y + 1, label);
        }

        private static bool HasDifferentNeighbor8(
            int[] labels,
            int width,
            int height,
            int x,
            int y,
            int label)
        {
            for (int dy = -1; dy <= 1; dy++)
            {
                for (int dx = -1; dx <= 1; dx++)
                {
                    if (dx == 0 && dy == 0)
                        continue;

                    int nx = x + dx;
                    int ny = y + dy;

                    if ((uint)nx >= (uint)width || (uint)ny >= (uint)height)
                        return true;

                    if (labels[ny * width + nx] != label)
                        return true;
                }
            }

            return false;
        }
    }
}
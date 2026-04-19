using System;
using System.Collections.Generic;

namespace YWTK.ImageDtoOps
{
    /// <summary>
    /// 连通域标记算子（纯 C# 简化版）
    ///
    /// 当前约束：
    /// - 仅支持 8bit 单通道二值图
    /// - 非 0 像素视为前景
    /// - 返回标签图与统计信息
    ///
    /// 实现方式：
    /// - BFS flood fill
    /// - 工程上直观稳定，适合第一版
    /// </summary>
    public static class ImageConnectedComponentsOps
    {
        /// <summary>
        /// 计算连通域标签图。
        /// 返回标签结果，其中 0 是背景，1..N 是前景连通域。
        /// </summary>
        public static ConnectedComponentsResult ConnectedComponents(
            ImageDataDto src,
            Connectivity connectivity = Connectivity.Connectivity8)
        {
            return ConnectedComponentsWithStats(src, connectivity);
        }

        /// <summary>
        /// 计算连通域标签图及统计信息。
        /// </summary>
        public static ConnectedComponentsResult ConnectedComponentsWithStats(
            ImageDataDto src,
            Connectivity connectivity = Connectivity.Connectivity8)
        {
            ValidateBinary8SingleChannel(src);

            return src.ImageMemoryMode == ImageMemoryMode.Managed
                ? ProcessManaged(src, connectivity)
                : ProcessUnmanaged(src, connectivity);
        }

        private static ConnectedComponentsResult ProcessManaged(
            ImageDataDto src,
            Connectivity connectivity)
        {
            byte[] image = src.ImageBytes!;
            int width = src.ImageWidth;
            int height = src.ImageHeight;
            int stride = ImageDataDtoHelper.GetStrideBytesPerRow(src);

            int[] labels = new int[width * height];
            var stats = new List<ConnectedComponentStat>();

            int currentLabel = 0;
            Queue<int> queue = new Queue<int>(1024);

            var neighborOffsets = GetNeighborOffsets(connectivity, width);

            for (int y = 0; y < height; y++)
            {
                int rowOffset = y * stride;
                int labelRowOffset = y * width;

                for (int x = 0; x < width; x++)
                {
                    int imgIndex = rowOffset + x;
                    int flatIndex = labelRowOffset + x;

                    if (image[imgIndex] == 0 || labels[flatIndex] != 0)
                        continue;

                    currentLabel++;

                    int minX = x, maxX = x, minY = y, maxY = y;
                    int area = 0;
                    long sumX = 0, sumY = 0;

                    labels[flatIndex] = currentLabel;
                    queue.Enqueue(flatIndex);

                    while (queue.Count > 0)
                    {
                        int idx = queue.Dequeue();
                        int cy = idx / width;
                        int cx = idx - cy * width;

                        area++;
                        sumX += cx;
                        sumY += cy;

                        if (cx < minX) minX = cx;
                        if (cx > maxX) maxX = cx;
                        if (cy < minY) minY = cy;
                        if (cy > maxY) maxY = cy;

                        foreach (var (dx, dy) in neighborOffsets)
                        {
                            int nx = cx + dx;
                            int ny = cy + dy;

                            if ((uint)nx >= (uint)width || (uint)ny >= (uint)height)
                                continue;

                            int nFlat = ny * width + nx;
                            if (labels[nFlat] != 0)
                                continue;

                            int nImg = ny * stride + nx;
                            if (image[nImg] == 0)
                                continue;

                            labels[nFlat] = currentLabel;
                            queue.Enqueue(nFlat);
                        }
                    }

                    stats.Add(new ConnectedComponentStat
                    {
                        Label = currentLabel,
                        Left = minX,
                        Top = minY,
                        Width = maxX - minX + 1,
                        Height = maxY - minY + 1,
                        Area = area,
                        CentroidX = area > 0 ? (double)sumX / area : 0,
                        CentroidY = area > 0 ? (double)sumY / area : 0
                    });
                }
            }

            return new ConnectedComponentsResult
            {
                Labels = labels,
                Width = width,
                Height = height,
                LabelCount = currentLabel + 1,
                Stats = stats
            };
        }

        private static unsafe ConnectedComponentsResult ProcessUnmanaged(
            ImageDataDto src,
            Connectivity connectivity)
        {
            byte* image = (byte*)src.Image.ToPointer();
            int width = src.ImageWidth;
            int height = src.ImageHeight;
            int stride = ImageDataDtoHelper.GetStrideBytesPerRow(src);

            int[] labels = new int[width * height];
            var stats = new List<ConnectedComponentStat>();

            int currentLabel = 0;
            Queue<int> queue = new Queue<int>(1024);

            var neighborOffsets = GetNeighborOffsets(connectivity, width);

            for (int y = 0; y < height; y++)
            {
                byte* rowPtr = image + y * stride;
                int labelRowOffset = y * width;

                for (int x = 0; x < width; x++)
                {
                    int flatIndex = labelRowOffset + x;

                    if (rowPtr[x] == 0 || labels[flatIndex] != 0)
                        continue;

                    currentLabel++;

                    int minX = x, maxX = x, minY = y, maxY = y;
                    int area = 0;
                    long sumX = 0, sumY = 0;

                    labels[flatIndex] = currentLabel;
                    queue.Enqueue(flatIndex);

                    while (queue.Count > 0)
                    {
                        int idx = queue.Dequeue();
                        int cy = idx / width;
                        int cx = idx - cy * width;

                        area++;
                        sumX += cx;
                        sumY += cy;

                        if (cx < minX) minX = cx;
                        if (cx > maxX) maxX = cx;
                        if (cy < minY) minY = cy;
                        if (cy > maxY) maxY = cy;

                        foreach (var (dx, dy) in neighborOffsets)
                        {
                            int nx = cx + dx;
                            int ny = cy + dy;

                            if ((uint)nx >= (uint)width || (uint)ny >= (uint)height)
                                continue;

                            int nFlat = ny * width + nx;
                            if (labels[nFlat] != 0)
                                continue;

                            byte* nRow = image + ny * stride;
                            if (nRow[nx] == 0)
                                continue;

                            labels[nFlat] = currentLabel;
                            queue.Enqueue(nFlat);
                        }
                    }

                    stats.Add(new ConnectedComponentStat
                    {
                        Label = currentLabel,
                        Left = minX,
                        Top = minY,
                        Width = maxX - minX + 1,
                        Height = maxY - minY + 1,
                        Area = area,
                        CentroidX = area > 0 ? (double)sumX / area : 0,
                        CentroidY = area > 0 ? (double)sumY / area : 0
                    });
                }
            }

            return new ConnectedComponentsResult
            {
                Labels = labels,
                Width = width,
                Height = height,
                LabelCount = currentLabel + 1,
                Stats = stats
            };
        }

        private static (int dx, int dy)[] GetNeighborOffsets(Connectivity connectivity, int width)
        {
            return connectivity == Connectivity.Connectivity4
                ? new[]
                {
                    ( 0, -1),
                    (-1,  0),
                    ( 1,  0),
                    ( 0,  1),
                }
                : new[]
                {
                    (-1, -1), (0, -1), (1, -1),
                    (-1,  0),           (1,  0),
                    (-1,  1), (0,  1), (1,  1),
                };
        }

        private static void ValidateBinary8SingleChannel(ImageDataDto src)
        {
            ImageDataDtoHelper.Validate(src);

            if (src.ImageDepth != 8)
                throw new NotSupportedException("ConnectedComponents only supports 8bit images.");

            if (src.ImageChannel != 1)
                throw new NotSupportedException("ConnectedComponents only supports single-channel images.");
        }
    }
}
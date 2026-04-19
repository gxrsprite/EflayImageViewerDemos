using System;
using System.Collections.Generic;

namespace YWTK.ImageDtoOps
{
    /// <summary>
    /// 轮廓几何基础函数。
    /// 
    /// 说明：
    /// - 这里不负责 FindContours
    /// - 只对已有点集进行几何计算
    /// </summary>
    public static class ImageContourGeometryOps
    {
        /// <summary>
        /// 计算轮廓面积。
        /// 使用鞋带公式。
        /// 
        /// 参数：
        /// - contour：轮廓点序列，按轮廓顺序排列
        /// - oriented：是否保留符号面积
        ///   false：返回绝对值
        ///   true：返回有向面积（顺逆时针可能正负不同）
        /// </summary>
        public static double ContourArea(IReadOnlyList<IntPoint> contour, bool oriented = false)
        {
            if (contour == null) throw new ArgumentNullException(nameof(contour));
            if (contour.Count < 3) return 0.0;

            long sum = 0;

            for (int i = 0; i < contour.Count; i++)
            {
                IntPoint p1 = contour[i];
                IntPoint p2 = contour[(i + 1) % contour.Count];

                sum += (long)p1.X * p2.Y - (long)p2.X * p1.Y;
            }

            double area = sum * 0.5;
            return oriented ? area : Math.Abs(area);
        }

        /// <summary>
        /// 计算轮廓周长/折线长度。
        /// 
        /// 参数：
        /// - closed=true：按闭合轮廓处理，最后一个点会连接回第一个点
        /// - closed=false：按普通折线处理
        /// </summary>
        public static double ArcLength(IReadOnlyList<IntPoint> contour, bool closed = true)
        {
            if (contour == null) throw new ArgumentNullException(nameof(contour));
            if (contour.Count < 2) return 0.0;

            double sum = 0.0;
            int end = closed ? contour.Count : contour.Count - 1;

            for (int i = 0; i < end; i++)
            {
                IntPoint p1 = contour[i];
                IntPoint p2 = contour[(i + 1) % contour.Count];

                long dx = (long)p2.X - p1.X;
                long dy = (long)p2.Y - p1.Y;

                sum += Math.Sqrt((double)dx * dx + (double)dy * dy);
            }

            return sum;
        }

        /// <summary>
        /// 计算轮廓的轴对齐包围框。
        /// 
        /// 返回规则：
        /// - X/Y 为最小坐标
        /// - Width = maxX - minX + 1
        /// - Height = maxY - minY + 1
        /// </summary>
        public static IntRect BoundingRect(IReadOnlyList<IntPoint> contour)
        {
            if (contour == null) throw new ArgumentNullException(nameof(contour));
            if (contour.Count == 0) return new IntRect(0, 0, 0, 0);

            int minX = contour[0].X;
            int minY = contour[0].Y;
            int maxX = contour[0].X;
            int maxY = contour[0].Y;

            for (int i = 1; i < contour.Count; i++)
            {
                IntPoint p = contour[i];

                if (p.X < minX) minX = p.X;
                if (p.Y < minY) minY = p.Y;
                if (p.X > maxX) maxX = p.X;
                if (p.Y > maxY) maxY = p.Y;
            }

            return new IntRect(
                minX,
                minY,
                maxX - minX + 1,
                maxY - minY + 1);
        }
    }
}
using System;

namespace Ruifei.ImageDtoOps
{
    /// <summary>
    /// 二值化算子。
    /// 
    /// 与 Threshold(Binary) 的区别：
    /// - Threshold(Binary) 固定输出 0 / maxValue
    /// - Binarize 支持输出 lowValue / highValue
    /// 
    /// 更适合业务直接生成：
    /// - 0 / 255
    /// - 0 / 1
    /// - 100 / 200
    /// </summary>
    public static class ImageBinaryOps
    {
        /// <summary>
        /// 二值化并返回新 DTO。
        /// 规则：
        /// src > threshold ? highValue : lowValue
        /// </summary>
        public static ImageDataDto Binarize(
            ImageDataDto src,
            int threshold,
            int lowValue,
            int highValue)
        {
            ImageDataDtoHelper.Validate(src);

            var dst = ImageDataDtoHelper.CreateManagedOutputLike(src, copyAlpha: true);
            BinarizeCore(src, dst, threshold, lowValue, highValue);
            return dst;
        }

        /// <summary>
        /// 原地二值化。
        /// </summary>
        public static void BinarizeInplace(
            ImageDataDto src,
            int threshold,
            int lowValue,
            int highValue)
        {
            ImageDataDtoHelper.Validate(src);
            BinarizeCore(src, src, threshold, lowValue, highValue);
        }

        private static unsafe void BinarizeCore(
            ImageDataDto src,
            ImageDataDto dst,
            int threshold,
            int lowValue,
            int highValue)
        {
            ImageDataDtoOpsHelper.ValidateSameShape(src, dst);

            int scalarCountPerRow = ImageDataDtoOpsHelper.GetScalarCountPerRow(src);
            int rowValidBytes = ImageDataDtoOpsHelper.GetRowValidBytes(src);
            int height = src.ImageHeight;
            int srcStride = ImageDataDtoHelper.GetStrideBytesPerRow(src);
            int dstStride = ImageDataDtoHelper.GetStrideBytesPerRow(dst);

            if (src.ImageDepth == 8)
            {
                byte th = (byte)Math.Clamp(threshold, 0, 255);
                byte lo = (byte)Math.Clamp(lowValue, 0, 255);
                byte hi = (byte)Math.Clamp(highValue, 0, 255);

                if (src.ImageMemoryMode == ImageMemoryMode.Managed &&
                    dst.ImageMemoryMode == ImageMemoryMode.Managed)
                {
                    fixed (byte* pSrc = src.ImageBytes!)
                    fixed (byte* pDst = dst.ImageBytes!)
                    {
                        Binarize8(pSrc, srcStride, pDst, dstStride, scalarCountPerRow, rowValidBytes, height, th, lo, hi);
                    }
                }
                else if (src.ImageMemoryMode == ImageMemoryMode.Managed)
                {
                    fixed (byte* pSrc = src.ImageBytes!)
                    {
                        byte* pDst = (byte*)dst.Image.ToPointer();
                        Binarize8(pSrc, srcStride, pDst, dstStride, scalarCountPerRow, rowValidBytes, height, th, lo, hi);
                    }
                }
                else if (dst.ImageMemoryMode == ImageMemoryMode.Managed)
                {
                    byte* pSrc = (byte*)src.Image.ToPointer();
                    fixed (byte* pDst = dst.ImageBytes!)
                    {
                        Binarize8(pSrc, srcStride, pDst, dstStride, scalarCountPerRow, rowValidBytes, height, th, lo, hi);
                    }
                }
                else
                {
                    byte* pSrc = (byte*)src.Image.ToPointer();
                    byte* pDst = (byte*)dst.Image.ToPointer();
                    Binarize8(pSrc, srcStride, pDst, dstStride, scalarCountPerRow, rowValidBytes, height, th, lo, hi);
                }
            }
            else if (src.ImageDepth == 16)
            {
                ushort th = (ushort)Math.Clamp(threshold, 0, 65535);
                ushort lo = (ushort)Math.Clamp(lowValue, 0, 65535);
                ushort hi = (ushort)Math.Clamp(highValue, 0, 65535);

                if (src.ImageMemoryMode == ImageMemoryMode.Managed &&
                    dst.ImageMemoryMode == ImageMemoryMode.Managed)
                {
                    fixed (byte* pSrcBytes = src.ImageBytes!)
                    fixed (byte* pDstBytes = dst.ImageBytes!)
                    {
                        Binarize16((ushort*)pSrcBytes, srcStride, (ushort*)pDstBytes, dstStride, scalarCountPerRow, rowValidBytes, height, th, lo, hi);
                    }
                }
                else if (src.ImageMemoryMode == ImageMemoryMode.Managed)
                {
                    fixed (byte* pSrcBytes = src.ImageBytes!)
                    {
                        ushort* pSrc = (ushort*)pSrcBytes;
                        ushort* pDst = (ushort*)dst.Image.ToPointer();
                        Binarize16(pSrc, srcStride, pDst, dstStride, scalarCountPerRow, rowValidBytes, height, th, lo, hi);
                    }
                }
                else if (dst.ImageMemoryMode == ImageMemoryMode.Managed)
                {
                    ushort* pSrc = (ushort*)src.Image.ToPointer();
                    fixed (byte* pDstBytes = dst.ImageBytes!)
                    {
                        Binarize16(pSrc, srcStride, (ushort*)pDstBytes, dstStride, scalarCountPerRow, rowValidBytes, height, th, lo, hi);
                    }
                }
                else
                {
                    ushort* pSrc = (ushort*)src.Image.ToPointer();
                    ushort* pDst = (ushort*)dst.Image.ToPointer();
                    Binarize16(pSrc, srcStride, pDst, dstStride, scalarCountPerRow, rowValidBytes, height, th, lo, hi);
                }
            }
            else
            {
                throw new NotSupportedException("Only ImageDepth 8/16 is supported.");
            }
        }

        private static unsafe void Binarize8(
            byte* src, int srcStride,
            byte* dst, int dstStride,
            int scalarCountPerRow,
            int rowValidBytes,
            int height,
            byte threshold,
            byte lowValue,
            byte highValue)
        {
            for (int y = 0; y < height; y++)
            {
                byte* s = src + y * srcStride;
                byte* d = dst + y * dstStride;

                for (int i = 0; i < scalarCountPerRow; i++)
                {
                    d[i] = s[i] > threshold ? highValue : lowValue;
                }

                ImageDataDtoOpsHelper.ZeroPadding(d, rowValidBytes, dstStride);
            }
        }

        private static unsafe void Binarize16(
            ushort* src, int srcStrideBytes,
            ushort* dst, int dstStrideBytes,
            int scalarCountPerRow,
            int rowValidBytes,
            int height,
            ushort threshold,
            ushort lowValue,
            ushort highValue)
        {
            int srcStride = srcStrideBytes / sizeof(ushort);
            int dstStride = dstStrideBytes / sizeof(ushort);

            for (int y = 0; y < height; y++)
            {
                ushort* s = src + y * srcStride;
                ushort* d = dst + y * dstStride;

                for (int i = 0; i < scalarCountPerRow; i++)
                {
                    d[i] = s[i] > threshold ? highValue : lowValue;
                }

                ImageDataDtoOpsHelper.ZeroPadding((byte*)d, rowValidBytes, dstStrideBytes);
            }
        }
    }
}
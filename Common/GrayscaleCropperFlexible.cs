using System;
using System.Drawing;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using System.Runtime.Intrinsics.X86;

public unsafe class GrayscaleCropperFlexible
{
    #region 普通crop
    public static byte* CropRegion(
       byte* source,
       int imageWidth,
       int imageHeight,
       int centerX,
       int centerY,
       int cropWidth,
       int cropHeight)
    {
        if (source == null)
            throw new ArgumentNullException(nameof(source));

        // 计算裁剪区域左上角坐标
        int startX = centerX - cropWidth / 2;
        int startY = centerY - cropHeight / 2;

        // 边界检查与修正（可选）
        if (startX < 0 || startY < 0 || startX + cropWidth > imageWidth || startY + cropHeight > imageHeight)
            throw new ArgumentOutOfRangeException("裁剪区域超出原图范围");

        // 申请新内存用于存放裁剪结果
        int croppedSize = cropWidth * cropHeight;
        byte* cropped = (byte*)Marshal.AllocHGlobal(croppedSize);
        if (cropped == null)
            throw new OutOfMemoryException();

        // 每行逐字节拷贝
        for (int y = 0; y < cropHeight; y++)
        {
            byte* srcRow = source + (startY + y) * imageWidth + startX;
            byte* dstRow = cropped + y * cropWidth;

            Buffer.MemoryCopy(srcRow, dstRow, cropWidth, cropWidth);
        }

        return cropped;
    }

    /// <summary>
    /// 从非托管图像内存裁剪区域，超出部分用白色填充。
    /// source: 源图像首地址 (void*)
    /// imageWidth,imageHeight: 源图像逻辑像素尺寸
    /// centerX,centerY: 裁剪中心（像素坐标）
    /// cropWidth,cropHeight: 裁剪尺寸（像素）
    /// pixelSize: 每像素字节数，1 或 2
    /// strideBytesPerRow: 源图像每行实际字节数（包含右侧 padding）
    /// 返回值: 指向新分配内存的 void*，大小为 cropWidth*cropHeight*pixelSize，需要调用者用 Marshal.FreeHGlobal 释放。
    /// </summary>
    public static void* CropRegionWithPadding(
        void* source,
        int imageWidth,
        int imageHeight,
        int centerX,
        int centerY,
        int cropWidth,
        int cropHeight,
        int pixelSize,
        int strideBytesPerRow)
    {
        if (source == null) throw new ArgumentNullException(nameof(source));
        if (pixelSize != 1 && pixelSize != 2) throw new ArgumentException("pixelSize must be 1 or 2");
        if (imageWidth <= 0 || imageHeight <= 0) throw new ArgumentException("invalid image size");
        if (cropWidth <= 0 || cropHeight <= 0) throw new ArgumentException("invalid crop size");
        if (strideBytesPerRow < imageWidth * pixelSize) throw new ArgumentException("strideBytesPerRow too small");

        long cropSizeBytesLong = (long)cropWidth * cropHeight * pixelSize;
        if (cropSizeBytesLong > int.MaxValue) throw new ArgumentException("crop size too large");
        int cropSizeBytes = (int)cropSizeBytesLong;

        // 分配目标内存
        void* destPtr = Marshal.AllocHGlobal(cropSizeBytes).ToPointer();
        if (destPtr == null) throw new OutOfMemoryException();

        // 先全部初始化为白色（255 或 ushort.MaxValue）
        if (pixelSize == 1)
        {
            // byte fill 255
            byte* db = (byte*)destPtr;
            // 快速填充：按 8 字节块填充可再优化，但这里用简单循环足够
            for (int i = 0; i < cropSizeBytes; i++)
                db[i] = 255;
        }
        else
        {
            // ushort fill 65535
            ushort* du = (ushort*)destPtr;
            int count = cropWidth * cropHeight;
            for (int i = 0; i < count; i++)
                du[i] = ushort.MaxValue;
        }

        // 计算裁剪框左上角在源图的坐标
        int startX = centerX - cropWidth / 2;
        int startY = centerY - cropHeight / 2;

        byte* srcBase = (byte*)source;
        byte* dstBase = (byte*)destPtr;

        for (int y = 0; y < cropHeight; y++)
        {
            int srcY = startY + y;
            if (srcY < 0 || srcY >= imageHeight)
            {
                // 整行在源图之外，保持白色（已初始化）
                continue;
            }

            // 计算水平重叠范围
            int overlapLeft = Math.Max(0, startX);
            int overlapRight = Math.Min(imageWidth, startX + cropWidth); // exclusive
            if (overlapLeft >= overlapRight)
                continue; // 本行没有重叠

            int overlapPixels = overlapRight - overlapLeft;
            long bytesToCopyLong = (long)overlapPixels * pixelSize;
            if (bytesToCopyLong > int.MaxValue) throw new ArgumentException("too many bytes to copy");
            int bytesToCopy = (int)bytesToCopyLong;

            // 源地址（字节）
            byte* srcRowStart = srcBase + (long)srcY * strideBytesPerRow + (long)overlapLeft * pixelSize;

            // 目标地址（字节）：目标行起始 + (overlapLeft - startX) * pixelSize
            int dstRowStartIndexPixels = y * cropWidth + (overlapLeft - startX);
            byte* dstRowStart = dstBase + (long)dstRowStartIndexPixels * pixelSize;

            // 执行一次块拷贝
            // Buffer.MemoryCopy(void* source, void* destination, long destinationSizeInBytes, long sourceBytesToCopy)
            // 这里 destinationSizeInBytes 至少是 bytesToCopy
            Buffer.MemoryCopy(srcRowStart, dstRowStart, bytesToCopy, bytesToCopy);
        }

        return destPtr;
    }
    #endregion

    #region 带padding和Alpha的crop

    /// <summary>
    /// 切图，去除padding，超出部分用透明，支持16bit和8bit
    /// </summary>
    /// <returns></returns>
    public static unsafe CropResult CropRegionWithPaddingAlpha(
    void* source,
    int imageWidth,
    int imageHeight,
    int centerX,
    int centerY,
    int cropWidth,
    int cropHeight,
    int pixelSize,
    int strideBytesPerRow
)
    {
        if (strideBytesPerRow == 0)
            strideBytesPerRow = imageWidth * pixelSize;

        int dstStride = cropWidth * pixelSize;

        byte* src = (byte*)source;

        byte* dst = (byte*)Marshal.AllocHGlobal(cropHeight * dstStride);
        byte* alpha = (byte*)Marshal.AllocHGlobal(cropHeight * cropWidth);

        int startX = centerX - cropWidth / 2;
        int startY = centerY - cropHeight / 2;

        for (int y = 0; y < cropHeight; y++)
        {
            int srcY = startY + y;

            byte* dstRow = dst + y * dstStride;
            byte* alphaRow = alpha + y * cropWidth;

            if (srcY < 0 || srcY >= imageHeight)
            {
                Unsafe.InitBlock(dstRow, 255, (uint)dstStride);
                Unsafe.InitBlock(alphaRow, 0, (uint)cropWidth);
                continue;
            }

            int srcX0 = startX;
            int srcX1 = startX + cropWidth;

            int copyX0 = srcX0 < 0 ? 0 : srcX0;
            int copyX1 = srcX1 > imageWidth ? imageWidth : srcX1;

            int copyWidth = copyX1 - copyX0;

            if (copyWidth <= 0)
            {
                Unsafe.InitBlock(dstRow, 255, (uint)dstStride);
                Unsafe.InitBlock(alphaRow, 0, (uint)cropWidth);
                continue;
            }

            int leftPad = copyX0 - srcX0;

            if (leftPad > 0)
            {
                Unsafe.InitBlock(dstRow, 255, (uint)(leftPad * pixelSize));
                Unsafe.InitBlock(alphaRow, 0, (uint)leftPad);
            }

            byte* srcRow = src + srcY * strideBytesPerRow + copyX0 * pixelSize;

            int copyBytes = copyWidth * pixelSize;

            Buffer.MemoryCopy(
                srcRow,
                dstRow + leftPad * pixelSize,
                dstStride - leftPad * pixelSize,
                copyBytes);

            Unsafe.InitBlock(alphaRow + leftPad, 255, (uint)copyWidth);

            int rightPad = cropWidth - leftPad - copyWidth;

            if (rightPad > 0)
            {
                Unsafe.InitBlock(dstRow + (leftPad + copyWidth) * pixelSize, 255, (uint)(rightPad * pixelSize));
                Unsafe.InitBlock(alphaRow + leftPad + copyWidth, 0, (uint)rightPad);
            }
        }

        return new CropResult
        {
            Image = dst,
            Alpha = alpha
        };
    }

    /// <summary>
    /// 切图，去除padding，超出部分用透明，16bit转8bit
    /// </summary>
    /// <returns></returns>
    public static unsafe CropResult CropRegionWithPaddingAlpha16To8(
    void* source,
    int imageWidth,
    int imageHeight,
    int centerX,
    int centerY,
    int cropWidth,
    int cropHeight,
    int strideBytesPerRow,
    int shift
)
    {
        if (strideBytesPerRow == 0)
            strideBytesPerRow = imageWidth * 2;

        byte* src = (byte*)source;

        byte* dst = (byte*)Marshal.AllocHGlobal(cropHeight * cropWidth);
        byte* alpha = (byte*)Marshal.AllocHGlobal(cropHeight * cropWidth);

        int startX = centerX - cropWidth / 2;
        int startY = centerY - cropHeight / 2;

        bool useAvx2 = System.Runtime.Intrinsics.X86.Avx2.IsSupported;

        for (int y = 0; y < cropHeight; y++)
        {
            int srcY = startY + y;

            byte* dstRow = dst + y * cropWidth;
            byte* alphaRow = alpha + y * cropWidth;

            if (srcY < 0 || srcY >= imageHeight)
            {
                Unsafe.InitBlock(dstRow, 255, (uint)cropWidth);
                Unsafe.InitBlock(alphaRow, 0, (uint)cropWidth);
                continue;
            }

            int srcX0 = startX;
            int srcX1 = startX + cropWidth;

            int copyX0 = srcX0 < 0 ? 0 : srcX0;
            int copyX1 = srcX1 > imageWidth ? imageWidth : srcX1;

            int copyWidth = copyX1 - copyX0;

            if (copyWidth <= 0)
            {
                Unsafe.InitBlock(dstRow, 255, (uint)cropWidth);
                Unsafe.InitBlock(alphaRow, 0, (uint)cropWidth);
                continue;
            }

            int leftPad = copyX0 - srcX0;

            if (leftPad > 0)
            {
                Unsafe.InitBlock(dstRow, 255, (uint)leftPad);
                Unsafe.InitBlock(alphaRow, 0, (uint)leftPad);
            }

            ushort* srcRow = (ushort*)(src + srcY * strideBytesPerRow) + copyX0;

            byte* dstPtr = dstRow + leftPad;

            if (useAvx2)
                ConvertAvx2(srcRow, dstPtr, copyWidth, shift);
            else
                ConvertScalar(srcRow, dstPtr, copyWidth, shift);

            Unsafe.InitBlock(alphaRow + leftPad, 255, (uint)copyWidth);

            int rightPad = cropWidth - leftPad - copyWidth;

            if (rightPad > 0)
            {
                Unsafe.InitBlock(dstRow + leftPad + copyWidth, 255, (uint)rightPad);
                Unsafe.InitBlock(alphaRow + leftPad + copyWidth, 0, (uint)rightPad);
            }
        }

        return new CropResult
        {
            Image = dst,
            Alpha = alpha
        };
    }

    static unsafe void ConvertScalar(
        ushort* src,
        byte* dst,
        int count,
        int shift)
    {
        for (int i = 0; i < count; i++)
        {
            dst[i] = (byte)(src[i] >> shift);
        }
    }

    static unsafe void ConvertAvx2(
        ushort* src,
        byte* dst,
        int count,
        int shift)
    {
        int i = 0;

        Vector256<ushort> shiftVec = Vector256.Create((ushort)shift);

        int simdCount = count & ~15;

        for (; i < simdCount; i += 16)
        {
            Vector256<ushort> v = Avx.LoadVector256(src + i);

            Vector256<ushort> shifted = Avx2.ShiftRightLogical(v, (byte)shift);

            Vector128<short> low = shifted.GetLower().AsInt16();
            Vector128<short> high = shifted.GetUpper().AsInt16();

            Vector128<byte> packed = Sse2.PackUnsignedSaturate(low, high);

            Sse2.Store(dst + i, packed);
        }

        for (; i < count; i++)
        {
            dst[i] = (byte)(src[i] >> shift);
        }
    }
    #endregion

    #region resize

    // Catmull-Rom cubic weight
    private static double CubicWeight(double x)
    {
        x = Math.Abs(x);
        if (x <= 1.0)
            return (1.5 * x - 2.5) * x * x + 1.0;
        else if (x < 2.0)
            return ((-0.5 * x + 2.5) * x - 4.0) * x + 2.0;
        return 0.0;
    }

    // Precomputed contribution for one axis
    private struct Contrib
    {
        public int BaseIndex;      // integer source index corresponding to offset -1
        public double W0, W1, W2, W3; // weights for offsets -1,0,1,2
    }

    /// <summary>
    /// Bicubic scale from source pointer to newly allocated destination pointer.
    /// Returns IntPtr to allocated memory (dstW * dstH * pixelSize). Caller must FreeHGlobal.
    /// srcStrideBytes: bytes per source row (may > srcW*pixelSize if row padding exists)
    /// </summary>
    public static IntPtr ScaleBicubicPointer(
        void* srcPtr,
        int srcW,
        int srcH,
        int dstW,
        int dstH,
        int pixelSize,               // 1 or 2
        int srcStrideBytes = 0)      // if 0, assumed srcW * pixelSize
    {
        if (srcPtr == null) throw new ArgumentNullException(nameof(srcPtr));
        if (pixelSize != 1 && pixelSize != 2) throw new ArgumentException("pixelSize must be 1 or 2");
        if (srcW <= 0 || srcH <= 0 || dstW <= 0 || dstH <= 0) throw new ArgumentException("Invalid dimensions");

        if (srcStrideBytes == 0) srcStrideBytes = srcW * pixelSize;

        IntPtr dstPtr = Marshal.AllocHGlobal(dstW * dstH * pixelSize);
        if (dstPtr == IntPtr.Zero) throw new OutOfMemoryException();

        // Precompute X contributions
        Contrib[] xContrib = new Contrib[dstW];
        double scaleX = (double)srcW / dstW;
        for (int dx = 0; dx < dstW; dx++)
        {
            double sx = dx * scaleX;
            int sxInt = (int)Math.Floor(sx);
            double frac = sx - sxInt;

            // Contribution base index corresponds to (sxInt - 1)
            int baseIndex = sxInt - 1;

            // weights for offsets -1, 0, 1, 2 using sample position (offset - frac)
            double w0 = CubicWeight(-1 - frac);
            double w1 = CubicWeight(0 - frac);
            double w2 = CubicWeight(1 - frac);
            double w3 = CubicWeight(2 - frac);

            // Clamp baseIndex later when used
            xContrib[dx].BaseIndex = baseIndex;
            xContrib[dx].W0 = w0;
            xContrib[dx].W1 = w1;
            xContrib[dx].W2 = w2;
            xContrib[dx].W3 = w3;
        }

        // Precompute Y contributions
        Contrib[] yContrib = new Contrib[dstH];
        double scaleY = (double)srcH / dstH;
        for (int dy = 0; dy < dstH; dy++)
        {
            double sy = dy * scaleY;
            int syInt = (int)Math.Floor(sy);
            double frac = sy - syInt;

            int baseIndex = syInt - 1;
            double w0 = CubicWeight(-1 - frac);
            double w1 = CubicWeight(0 - frac);
            double w2 = CubicWeight(1 - frac);
            double w3 = CubicWeight(2 - frac);

            yContrib[dy].BaseIndex = baseIndex;
            yContrib[dy].W0 = w0;
            yContrib[dy].W1 = w1;
            yContrib[dy].W2 = w2;
            yContrib[dy].W3 = w3;
        }

        byte* srcBase = (byte*)srcPtr;
        byte* dstBase = (byte*)dstPtr;

        // Parallelize by destination rows
        Parallel.For(0, dstH, new ParallelOptions { MaxDegreeOfParallelism = Environment.ProcessorCount }, dy =>
        {
            Contrib yc = yContrib[dy];
            for (int dx = 0; dx < dstW; dx++)
            {
                Contrib xc = xContrib[dx];

                // Accumulators
                double accum = 0.0;
                double weightSum = 0.0;

                // Loop over 4x4 neighborhood
                for (int m = 0; m < 4; m++)
                {
                    int sy = yc.BaseIndex + m;
                    // clamp sy
                    if (sy < 0) sy = 0;
                    else if (sy >= srcH) sy = srcH - 1;

                    double wy = (m == 0) ? yc.W0 : (m == 1) ? yc.W1 : (m == 2) ? yc.W2 : yc.W3;

                    // pointer to start of this source row
                    byte* srcRow = srcBase + sy * srcStrideBytes;

                    for (int n = 0; n < 4; n++)
                    {
                        int sx = xc.BaseIndex + n;
                        if (sx < 0) sx = 0;
                        else if (sx >= srcW) sx = srcW - 1;

                        double wx = (n == 0) ? xc.W0 : (n == 1) ? xc.W1 : (n == 2) ? xc.W2 : xc.W3;
                        double w = wx * wy;
                        weightSum += w;

                        // read sample
                        if (pixelSize == 1)
                        {
                            byte v = srcRow[sx * 1];
                            accum += v * w;
                        }
                        else // pixelSize == 2
                        {
                            ushort* p = (ushort*)(srcRow + sx * 2);
                            accum += p[0] * w;
                        }
                    }
                }

                // normalize and clamp
                double value = (weightSum == 0.0) ? 0.0 : accum / weightSum;
                if (pixelSize == 1)
                {
                    int iv = (int)Math.Round(value);
                    if (iv < 0) iv = 0;
                    else if (iv > 255) iv = 255;
                    dstBase[dy * dstW * 1 + dx * 1] = (byte)iv;
                }
                else
                {
                    long pos = ((long)dy * dstW + dx) * 2;
                    int iv = (int)Math.Round(value);
                    if (iv < 0) iv = 0;
                    else if (iv > ushort.MaxValue) iv = ushort.MaxValue;
                    ushort* outp = (ushort*)(dstBase + pos);
                    outp[0] = (ushort)iv;
                }
            }
        });

        return dstPtr;
    }
    #endregion

    #region bmp编码
    /// <summary>
    /// 将指针指向的图像数据编码为 8-bit 灰度 BMP 写入 MemoryStream 并返回（流位置设为 0）。
    /// pixelSize: 1 -> 8-bit grayscale (already), 2 -> 16-bit grayscale (converted to 8-bit).
    /// srcStrideBytes: 如果为 0 则使用 width * pixelSize
    /// </summary>
    public static MemoryStream SavePointerAs8BitBmpToStream(
        void* srcPtr,
        int width,
        int height,
        int pixelSize,
        int srcStrideBytes = 0)
    {
        if (srcPtr == null) throw new ArgumentNullException(nameof(srcPtr));
        if (width <= 0 || height <= 0) throw new ArgumentException("Invalid dimensions");
        if (pixelSize != 1 && pixelSize != 2) throw new ArgumentException("pixelSize must be 1 or 2");

        if (srcStrideBytes == 0) srcStrideBytes = width * pixelSize;

        // target is 8-bit indexed BMP, rows padded to 4 bytes
        const int bitsPerPixel = 8;
        int dstRowBytes = ((width + 3) / 4) * 4;
        int paletteBytes = 256 * 4; // 256 entries * 4 bytes (B,G,R,0)

        int bmpDataSize = dstRowBytes * height;
        const int fileHeaderSize = 14;
        const int dibHeaderSize = 40;
        int bfOffBits = fileHeaderSize + dibHeaderSize + paletteBytes;
        long fileSize = (long)bfOffBits + bmpDataSize;

        if (fileSize > int.MaxValue)
            throw new ArgumentException("Resulting BMP too large to fit in MemoryStream as single buffer.");

        var ms = new MemoryStream((int)fileSize);
        using (var bw = new BinaryWriter(ms, System.Text.Encoding.UTF8, leaveOpen: true))
        {
            // BITMAPFILEHEADER
            bw.Write((byte)'B');
            bw.Write((byte)'M');
            bw.Write((uint)fileSize);    // bfSize
            bw.Write((ushort)0);         // bfReserved1
            bw.Write((ushort)0);         // bfReserved2
            bw.Write((uint)bfOffBits);   // bfOffBits

            // BITMAPINFOHEADER
            bw.Write((uint)dibHeaderSize); // biSize
            bw.Write((int)width);          // biWidth
            bw.Write((int)height);         // biHeight (positive -> bottom-up)
            bw.Write((ushort)1);           // biPlanes
            bw.Write((ushort)bitsPerPixel);// biBitCount
            bw.Write((uint)0);             // biCompression = BI_RGB
            bw.Write((uint)bmpDataSize);   // biSizeImage
            bw.Write((int)0);              // biXPelsPerMeter
            bw.Write((int)0);              // biYPelsPerMeter
            bw.Write((uint)256);           // biClrUsed
            bw.Write((uint)0);             // biClrImportant

            // Palette: 256-entry grayscale (B,G,R,0)
            for (int i = 0; i < 256; i++)
            {
                bw.Write((byte)i); // B
                bw.Write((byte)i); // G
                bw.Write((byte)i); // R
                bw.Write((byte)0); // reserved
            }

            // Pixel data (bottom-up)
            byte* srcBase = (byte*)srcPtr;
            int padLen = dstRowBytes - width;
            byte[] pad = padLen > 0 ? new byte[padLen] : Array.Empty<byte>();

            // Reusable row buffer for 16-bit->8-bit conversion
            byte[] rowBuf = null;
            if (pixelSize == 2)
                rowBuf = new byte[dstRowBytes];

            for (int row = height - 1; row >= 0; row--)
            {
                byte* srcRow = srcBase + (long)row * srcStrideBytes;

                if (pixelSize == 1)
                {
                    // Write width bytes directly (source may have stride/padding)
                    bw.Write(new ReadOnlySpan<byte>(srcRow, width));
                    if (padLen > 0) bw.Write(pad);
                }
                else // pixelSize == 2
                {
                    // convert each ushort -> byte and fill rowBuf[0..width-1], then pad
                    int outIdx = 0;
                    for (int x = 0; x < width; x++)
                    {
                        ushort val = ((ushort*)(srcRow + x * 2))[0];
                        // linear scale 16-bit -> 8-bit with rounding
                        int v = (val * 255 + 32767) / 65535;
                        if (v < 0) v = 0; else if (v > 255) v = 255;
                        rowBuf[outIdx++] = (byte)v;
                    }
                    // pad remaining bytes if any
                    if (padLen > 0)
                        Array.Clear(rowBuf, outIdx, padLen);

                    bw.Write(rowBuf, 0, dstRowBytes);
                }
            }

            bw.Flush();
        }

        ms.Position = 0;
        return ms;
    }
    #endregion
}

using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;


internal class GrayscaleImageTransformPointer
{
    #region 16转8
    public static unsafe byte* Convert16To8(
    void* source,
    int width,
    int height,
    int strideBytesPerRow,
    int shift)
    {
        if (source == null)
            return null;

        if (shift < 0) shift = 0;
        if (shift > 15) shift = 15;

        int dstSize = width * height;
        byte* dst = (byte*)NativeMemory.Alloc((nuint)dstSize);

        ushort* srcBase = (ushort*)source;

        for (int y = 0; y < height; y++)
        {
            ushort* srcRow = (ushort*)((byte*)source + y * strideBytesPerRow);
            byte* dstRow = dst + y * width;

            for (int x = 0; x < width; x++)
            {
                uint v = (uint)(srcRow[x] >> shift);
                if (v > 255) v = 255;
                dstRow[x] = (byte)v;
            }
        }

        return dst;
    }
    #endregion

    #region 旋转
    public static unsafe byte* Rotate90CW(
    byte* source,
    int width,
    int height)
    {
        if (source == null)
            return null;

        byte* dst = (byte*)NativeMemory.Alloc((nuint)(width * height));

        // 输出尺寸：height x width
        for (int y = 0; y < height; y++)
        {
            byte* srcRow = source + y * width;
            for (int x = 0; x < width; x++)
            {
                int dstX = height - 1 - y;
                int dstY = x;
                dst[dstY * height + dstX] = srcRow[x];
            }
        }

        return dst;
    }

    public static unsafe byte* Rotate90CCW(
    byte* source,
    int width,
    int height)
    {
        if (source == null)
            return null;

        byte* dst = (byte*)NativeMemory.Alloc((nuint)(width * height));

        // 输出尺寸：height x width
        for (int y = 0; y < height; y++)
        {
            byte* srcRow = source + y * width;
            for (int x = 0; x < width; x++)
            {
                int dstX = y;
                int dstY = width - 1 - x;
                dst[dstY * height + dstX] = srcRow[x];
            }
        }

        return dst;
    }

    public static unsafe byte* Rotate180(
    byte* source,
    int width,
    int height)
    {
        if (source == null)
            return null;

        int size = width * height;
        byte* dst = (byte*)NativeMemory.Alloc((nuint)size);

        for (int y = 0; y < height; y++)
        {
            byte* srcRow = source + y * width;
            for (int x = 0; x < width; x++)
            {
                int dstX = width - 1 - x;
                int dstY = height - 1 - y;
                dst[dstY * width + dstX] = srcRow[x];
            }
        }

        return dst;
    }

    public static unsafe byte* Rotate270CW(
    byte* source,
    int width,
    int height)
    {
        return Rotate90CCW(source, width, height);
    }


    #endregion

    #region 翻转
    public static unsafe byte* FlipHorizontal(byte* source, int width, int height)
    {
        if (source == null) return null;

        byte* dst = (byte*)NativeMemory.Alloc((nuint)(width * height));

        for (int y = 0; y < height; y++)
        {
            byte* srcRow = source + y * width;
            byte* dstRow = dst + y * width;

            for (int x = 0; x < width; x++)
            {
                dstRow[width - 1 - x] = srcRow[x];
            }
        }

        return dst;
    }

    public static unsafe byte* FlipVertical(byte* source, int width, int height)
    {
        if (source == null) return null;

        byte* dst = (byte*)NativeMemory.Alloc((nuint)(width * height));

        for (int y = 0; y < height; y++)
        {
            byte* srcRow = source + y * width;
            byte* dstRow = dst + (height - 1 - y) * width;

            Buffer.MemoryCopy(srcRow, dstRow, width, width);
        }

        return dst;
    }


    public static unsafe byte* ApplyFlip(
        byte* source,
        int width,
        int height,
        bool flipX,
        bool flipY)
    {
        byte* current = Clone(source, width, height);

        if (flipX)
        {
            byte* next = FlipHorizontal(current, width, height);
            NativeMemory.Free(current);
            current = next;
        }

        if (flipY)
        {
            byte* next = FlipVertical(current, width, height);
            NativeMemory.Free(current);
            current = next;
        }

        return current;
    }
    #endregion


    public static unsafe byte* Clone(byte* source, int width, int height)
    {
        if (source == null) return null;

        int size = width * height;
        byte* dst = (byte*)NativeMemory.Alloc((nuint)size);
        Buffer.MemoryCopy(source, dst, size, size);
        return dst;
    }


}

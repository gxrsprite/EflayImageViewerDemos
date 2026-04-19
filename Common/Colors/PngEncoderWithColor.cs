using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

using System;
using System.Buffers;
using System.IO;
using System.IO.Compression;
using System.Runtime.CompilerServices;
using System.Buffers.Binary;
using System.Threading.Tasks;

public static unsafe class PngEncoder
{
    private static readonly byte[] Signature =
    {
        137, 80, 78, 71, 13, 10, 26, 10
    };

    private const int BLOCK_ROWS = 64;

    private static readonly uint[] CrcTable = CreateCrcTable();

    private enum PngColorType : byte
    {
        Grayscale = 0,
        Truecolor = 2,
        IndexedColor = 3,
        GrayscaleWithAlpha = 4,
        TruecolorWithAlpha = 6
    }

    #region Public API

    public static unsafe void Encode(ImageDataDto image, Stream output)
    {
        if (image == null) throw new ArgumentNullException(nameof(image));
        if (output == null) throw new ArgumentNullException(nameof(output));
        if (image.ImageWidth <= 0 || image.ImageHeight <= 0) throw new ArgumentException("Invalid image size.");
        if (image.ImageChannel != 1) throw new NotSupportedException("ImageDataDto currently only supports grayscale PNG encoding.");

        int strideBytesPerRow = image.StrideBytesPerRow;
        int requiredImageBytes = GetRequiredImageBytes(
            image.ImageWidth,
            image.ImageHeight,
            image.ImageChannel,
            image.ImageDepth,
            strideBytesPerRow);

        int requiredAlphaBytes = GetRequiredAlphaBytes(image.ImageWidth, image.ImageHeight);

        WithImagePointer(
            image.ImageMemoryMode,
            image.Image,
            image.ImageBytes,
            requiredImageBytes,
            pImage =>
            {
                WithOptionalAlphaPointer(
                    image.AlphaMemoryMode,
                    image.Alpha,
                    image.AlphaBytes,
                    requiredAlphaBytes,
                    pAlpha =>
                    {
                        if (image.ImageDepth == 8)
                        {
                            if (pAlpha != null)
                            {
                                WriteGrayAlphaPng8(
                                    output,
                                    pImage,
                                    pAlpha,
                                    image.ImageWidth,
                                    image.ImageHeight,
                                    strideBytesPerRow <= 0 ? image.ImageWidth : strideBytesPerRow,
                                    image.ImageWidth);
                            }
                            else
                            {
                                EncodeGray8(
                                    pImage,
                                    image.ImageWidth,
                                    image.ImageHeight,
                                    output,
                                    strideBytesPerRow);
                            }

                            return;
                        }

                        if (image.ImageDepth == 16)
                        {
                            if (pAlpha != null)
                            {
                                WriteGrayAlphaPng16(
                                    output,
                                    (ushort*)pImage,
                                    pAlpha,
                                    image.ImageWidth,
                                    image.ImageHeight,
                                    strideBytesPerRow <= 0 ? image.ImageWidth * 2 : strideBytesPerRow,
                                    image.ImageWidth);
                            }
                            else
                            {
                                EncodeGray16(
                                    pImage,
                                    image.ImageWidth,
                                    image.ImageHeight,
                                    output,
                                    strideBytesPerRow);
                            }

                            return;
                        }

                        throw new NotSupportedException($"Unsupported ImageDepth: {image.ImageDepth}");
                    });
            });
    }

    public static unsafe void Encode(ImageColorDto image, Stream output)
    {
        if (image == null) throw new ArgumentNullException(nameof(image));
        if (output == null) throw new ArgumentNullException(nameof(output));
        if (image.ImageWidth <= 0 || image.ImageHeight <= 0) throw new ArgumentException("Invalid image size.");

        if (image.ColorSpace != ImageColorSpace.RGB)
            throw new NotSupportedException("Only RGB color space is currently supported for direct PNG encoding.");

        if (image.StorageLayout != ImageStorageLayout.Interleaved)
            throw new NotSupportedException("Only interleaved RGB layout is currently supported.");

        int strideBytesPerRow = image.StrideBytesPerRow;
        int requiredImageBytes = GetRequiredImageBytes(
            image.ImageWidth,
            image.ImageHeight,
            image.ImageChannel,
            image.ImageDepth,
            strideBytesPerRow);

        int requiredAlphaBytes = GetRequiredAlphaBytes(image.ImageWidth, image.ImageHeight);

        WithImagePointer(
            image.ImageMemoryMode,
            image.Image,
            image.ImageBytes,
            requiredImageBytes,
            pImage =>
            {
                WithOptionalAlphaPointer(
                    image.AlphaMemoryMode,
                    image.Alpha,
                    image.AlphaBytes,
                    requiredAlphaBytes,
                    pAlpha =>
                    {
                        bool hasSeparateAlpha =
                            image.AlphaMode == ImageAlphaMode.SeparatePlane8Bit &&
                            pAlpha != null;

                        if (image.ImageDepth == 8)
                        {
                            if (image.RgbOrder == ImageRgbOrder.RGB && image.ImageChannel == 3 && !hasSeparateAlpha)
                            {
                                WriteRgbPng8(output, pImage, image.ImageWidth, image.ImageHeight, strideBytesPerRow);
                                return;
                            }

                            if (image.RgbOrder == ImageRgbOrder.RGB && image.ImageChannel == 3 && hasSeparateAlpha)
                            {
                                WriteRgbAlphaPng8(
                                    output,
                                    pImage,
                                    pAlpha,
                                    image.ImageWidth,
                                    image.ImageHeight,
                                    strideBytesPerRow,
                                    image.ImageWidth);
                                return;
                            }

                            if (image.RgbOrder == ImageRgbOrder.BGR && image.ImageChannel == 3 && !hasSeparateAlpha)
                            {
                                WriteBgrPng8(output, pImage, image.ImageWidth, image.ImageHeight, strideBytesPerRow);
                                return;
                            }

                            if (image.RgbOrder == ImageRgbOrder.BGR && image.ImageChannel == 3 && hasSeparateAlpha)
                            {
                                WriteBgrAlphaPng8(
                                    output,
                                    pImage,
                                    pAlpha,
                                    image.ImageWidth,
                                    image.ImageHeight,
                                    strideBytesPerRow,
                                    image.ImageWidth);
                                return;
                            }
                        }
                        else if (image.ImageDepth == 16)
                        {
                            if (image.RgbOrder == ImageRgbOrder.RGB && image.ImageChannel == 3 && !hasSeparateAlpha)
                            {
                                WriteRgbPng16(output, (ushort*)pImage, image.ImageWidth, image.ImageHeight, strideBytesPerRow);
                                return;
                            }

                            if (image.RgbOrder == ImageRgbOrder.BGR && image.ImageChannel == 3 && !hasSeparateAlpha)
                            {
                                WriteBgrPng16(output, (ushort*)pImage, image.ImageWidth, image.ImageHeight, strideBytesPerRow);
                                return;
                            }

                            if (image.ImageChannel == 3 && hasSeparateAlpha)
                            {
                                if (image.RgbOrder == ImageRgbOrder.RGB)
                                {
                                    WriteRgb16Alpha8_AsRgba8(
                                        output,
                                        (ushort*)pImage,
                                        pAlpha,
                                        image.ImageWidth,
                                        image.ImageHeight,
                                        strideBytesPerRow,
                                        image.ImageWidth,
                                        image.RealDepth);
                                    return;
                                }

                                if (image.RgbOrder == ImageRgbOrder.BGR)
                                {
                                    WriteBgr16Alpha8_AsRgba8(
                                        output,
                                        (ushort*)pImage,
                                        pAlpha,
                                        image.ImageWidth,
                                        image.ImageHeight,
                                        strideBytesPerRow,
                                        image.ImageWidth,
                                        image.RealDepth);
                                    return;
                                }
                            }
                        }

                        throw new NotSupportedException(
                            $"Unsupported color PNG format. Depth={image.ImageDepth}, Channel={image.ImageChannel}, RgbOrder={image.RgbOrder}, AlphaMode={image.AlphaMode}");
                    });
            });
    }

    #endregion

    #region Gray Public

    public static void EncodeGray8(void* src, int width, int height, Stream output, int strideBytesPerRow = 0)
    {
        if (src == null) throw new ArgumentNullException(nameof(src));
        if (strideBytesPerRow <= 0) strideBytesPerRow = width;

        output.Write(Signature);
        WriteIHDR(output, width, height, 8, (byte)PngColorType.Grayscale);
        WriteIDATGray8(output, (byte*)src, width, height, strideBytesPerRow);
        WriteIEND(output);
    }

    public static void EncodeGray8(byte[] src, int width, int height, Stream output, int strideBytesPerRow = 0)
    {
        if (src == null) throw new ArgumentNullException(nameof(src));
        if (strideBytesPerRow <= 0) strideBytesPerRow = width;

        fixed (byte* p = src)
        {
            EncodeGray8(p, width, height, output, strideBytesPerRow);
        }
    }

    public static void EncodeGray16(void* src, int width, int height, Stream output, int strideBytesPerRow = 0)
    {
        if (src == null) throw new ArgumentNullException(nameof(src));
        if (strideBytesPerRow <= 0) strideBytesPerRow = width * 2;

        output.Write(Signature);
        WriteIHDR(output, width, height, 16, (byte)PngColorType.Grayscale);
        WriteIDATGray16(output, (ushort*)src, width, height, strideBytesPerRow);
        WriteIEND(output);
    }

    public static void EncodeGray16(byte[] src, int width, int height, Stream output, int strideBytesPerRow = 0)
    {
        if (src == null) throw new ArgumentNullException(nameof(src));
        if (strideBytesPerRow <= 0) strideBytesPerRow = width * 2;

        fixed (byte* p = src)
        {
            EncodeGray16(p, width, height, output, strideBytesPerRow);
        }
    }

    /// <summary>
    /// 8bit 灰度 + 8bit Alpha PNG
    /// </summary>
    public static void WriteGrayAlphaPng8(
        Stream s,
        byte* gray,
        byte* alpha,
        int width,
        int height,
        int grayStrideBytesPerRow = 0,
        int alphaStrideBytesPerRow = 0)
    {
        if (grayStrideBytesPerRow <= 0) grayStrideBytesPerRow = width;
        if (alphaStrideBytesPerRow <= 0) alphaStrideBytesPerRow = width;

        s.Write(Signature);
        WriteIHDR(s, width, height, 8, (byte)PngColorType.GrayscaleWithAlpha);
        WriteIDATGrayAlpha8(s, gray, alpha, width, height, grayStrideBytesPerRow, alphaStrideBytesPerRow);
        WriteChunk(s, "IEND", ReadOnlySpan<byte>.Empty);
    }

    /// <summary>
    /// 8bit 灰度 + 8bit Alpha PNG
    /// </summary>
    public static void WriteGrayAlphaPng8(
        Stream s,
        byte[] gray,
        byte[] alpha,
        int width,
        int height,
        int grayStrideBytesPerRow = 0,
        int alphaStrideBytesPerRow = 0)
    {
        if (gray == null) throw new ArgumentNullException(nameof(gray));
        if (alpha == null) throw new ArgumentNullException(nameof(alpha));
        if (grayStrideBytesPerRow <= 0) grayStrideBytesPerRow = width;
        if (alphaStrideBytesPerRow <= 0) alphaStrideBytesPerRow = width;

        fixed (byte* pGray = gray, pAlpha = alpha)
        {
            WriteGrayAlphaPng8(s, pGray, pAlpha, width, height, grayStrideBytesPerRow, alphaStrideBytesPerRow);
        }
    }

    /// <summary>
    /// 16bit 灰度 + 8bit Alpha，写入PNG时扩成 Gray16 + Alpha16
    /// </summary>
    public static void WriteGrayAlphaPng16(
        Stream s,
        ushort* gray16,
        byte* alpha8,
        int width,
        int height,
        int grayStrideBytesPerRow = 0,
        int alphaStrideBytesPerRow = 0)
    {
        if (grayStrideBytesPerRow <= 0) grayStrideBytesPerRow = width * 2;
        if (alphaStrideBytesPerRow <= 0) alphaStrideBytesPerRow = width;

        s.Write(Signature);
        WriteIHDR(s, width, height, 16, (byte)PngColorType.GrayscaleWithAlpha);
        WriteIDATGrayAlpha16(s, gray16, alpha8, width, height, grayStrideBytesPerRow, alphaStrideBytesPerRow);
        WriteChunk(s, "IEND", ReadOnlySpan<byte>.Empty);
    }

    /// <summary>
    /// 16bit 灰度 + 8bit Alpha，写入PNG时扩成 Gray16 + Alpha16
    /// </summary>
    public static void WriteGrayAlphaPng16(
        Stream s,
        byte[] gray16,
        byte[] alpha8,
        int width,
        int height,
        int grayStrideBytesPerRow = 0,
        int alphaStrideBytesPerRow = 0)
    {
        if (gray16 == null) throw new ArgumentNullException(nameof(gray16));
        if (alpha8 == null) throw new ArgumentNullException(nameof(alpha8));
        if (grayStrideBytesPerRow <= 0) grayStrideBytesPerRow = width * 2;
        if (alphaStrideBytesPerRow <= 0) alphaStrideBytesPerRow = width;

        fixed (byte* pGray = gray16, pAlpha = alpha8)
        {
            WriteGrayAlphaPng16(s, (ushort*)pGray, pAlpha, width, height, grayStrideBytesPerRow, alphaStrideBytesPerRow);
        }
    }

    #endregion

    #region RGB Public

    public static void WriteRgbPng8(Stream s, byte* rgb, int width, int height, int strideBytesPerRow = 0)
    {
        if (strideBytesPerRow <= 0) strideBytesPerRow = width * 3;

        s.Write(Signature);
        WriteIHDR(s, width, height, 8, (byte)PngColorType.Truecolor);
        WriteIDATRgb8(s, rgb, width, height, strideBytesPerRow, bgrInput: false);
        WriteIEND(s);
    }

    public static void WriteRgbPng8(Stream s, byte[] rgb, int width, int height, int strideBytesPerRow = 0)
    {
        if (rgb == null) throw new ArgumentNullException(nameof(rgb));
        if (strideBytesPerRow <= 0) strideBytesPerRow = width * 3;

        fixed (byte* p = rgb)
        {
            WriteRgbPng8(s, p, width, height, strideBytesPerRow);
        }
    }

    public static void WriteBgrPng8(Stream s, byte* bgr, int width, int height, int strideBytesPerRow = 0)
    {
        if (strideBytesPerRow <= 0) strideBytesPerRow = width * 3;

        s.Write(Signature);
        WriteIHDR(s, width, height, 8, (byte)PngColorType.Truecolor);
        WriteIDATRgb8(s, bgr, width, height, strideBytesPerRow, bgrInput: true);
        WriteIEND(s);
    }

    public static void WriteBgrPng8(Stream s, byte[] bgr, int width, int height, int strideBytesPerRow = 0)
    {
        if (bgr == null) throw new ArgumentNullException(nameof(bgr));
        if (strideBytesPerRow <= 0) strideBytesPerRow = width * 3;

        fixed (byte* p = bgr)
        {
            WriteBgrPng8(s, p, width, height, strideBytesPerRow);
        }
    }

    public static void WriteRgbAlphaPng8(
        Stream s,
        byte* rgb,
        byte* alpha,
        int width,
        int height,
        int rgbStrideBytesPerRow = 0,
        int alphaStrideBytesPerRow = 0)
    {
        if (rgbStrideBytesPerRow <= 0) rgbStrideBytesPerRow = width * 3;
        if (alphaStrideBytesPerRow <= 0) alphaStrideBytesPerRow = width;

        s.Write(Signature);
        WriteIHDR(s, width, height, 8, (byte)PngColorType.TruecolorWithAlpha);
        WriteIDATRgbAlpha8(s, rgb, alpha, width, height, rgbStrideBytesPerRow, alphaStrideBytesPerRow, bgrInput: false);
        WriteIEND(s);
    }

    public static void WriteRgbAlphaPng8(
        Stream s,
        byte[] rgb,
        byte[] alpha,
        int width,
        int height,
        int rgbStrideBytesPerRow = 0,
        int alphaStrideBytesPerRow = 0)
    {
        if (rgb == null) throw new ArgumentNullException(nameof(rgb));
        if (alpha == null) throw new ArgumentNullException(nameof(alpha));
        if (rgbStrideBytesPerRow <= 0) rgbStrideBytesPerRow = width * 3;
        if (alphaStrideBytesPerRow <= 0) alphaStrideBytesPerRow = width;

        fixed (byte* pRgb = rgb, pAlpha = alpha)
        {
            WriteRgbAlphaPng8(s, pRgb, pAlpha, width, height, rgbStrideBytesPerRow, alphaStrideBytesPerRow);
        }
    }

    public static void WriteBgrAlphaPng8(
        Stream s,
        byte* bgr,
        byte* alpha,
        int width,
        int height,
        int bgrStrideBytesPerRow = 0,
        int alphaStrideBytesPerRow = 0)
    {
        if (bgrStrideBytesPerRow <= 0) bgrStrideBytesPerRow = width * 3;
        if (alphaStrideBytesPerRow <= 0) alphaStrideBytesPerRow = width;

        s.Write(Signature);
        WriteIHDR(s, width, height, 8, (byte)PngColorType.TruecolorWithAlpha);
        WriteIDATRgbAlpha8(s, bgr, alpha, width, height, bgrStrideBytesPerRow, alphaStrideBytesPerRow, bgrInput: true);
        WriteIEND(s);
    }

    public static void WriteBgrAlphaPng8(
        Stream s,
        byte[] bgr,
        byte[] alpha,
        int width,
        int height,
        int bgrStrideBytesPerRow = 0,
        int alphaStrideBytesPerRow = 0)
    {
        if (bgr == null) throw new ArgumentNullException(nameof(bgr));
        if (alpha == null) throw new ArgumentNullException(nameof(alpha));
        if (bgrStrideBytesPerRow <= 0) bgrStrideBytesPerRow = width * 3;
        if (alphaStrideBytesPerRow <= 0) alphaStrideBytesPerRow = width;

        fixed (byte* pBgr = bgr, pAlpha = alpha)
        {
            WriteBgrAlphaPng8(s, pBgr, pAlpha, width, height, bgrStrideBytesPerRow, alphaStrideBytesPerRow);
        }
    }

    public static void WriteRgbPng16(Stream s, ushort* rgb16, int width, int height, int strideBytesPerRow = 0)
    {
        if (strideBytesPerRow <= 0) strideBytesPerRow = width * 3 * 2;

        s.Write(Signature);
        WriteIHDR(s, width, height, 16, (byte)PngColorType.Truecolor);
        WriteIDATRgb16(s, rgb16, width, height, strideBytesPerRow, bgrInput: false);
        WriteIEND(s);
    }

    public static void WriteRgbPng16(Stream s, byte[] rgb16, int width, int height, int strideBytesPerRow = 0)
    {
        if (rgb16 == null) throw new ArgumentNullException(nameof(rgb16));
        if (strideBytesPerRow <= 0) strideBytesPerRow = width * 3 * 2;

        fixed (byte* p = rgb16)
        {
            WriteRgbPng16(s, (ushort*)p, width, height, strideBytesPerRow);
        }
    }

    public static void WriteBgrPng16(Stream s, ushort* bgr16, int width, int height, int strideBytesPerRow = 0)
    {
        if (strideBytesPerRow <= 0) strideBytesPerRow = width * 3 * 2;

        s.Write(Signature);
        WriteIHDR(s, width, height, 16, (byte)PngColorType.Truecolor);
        WriteIDATRgb16(s, bgr16, width, height, strideBytesPerRow, bgrInput: true);
        WriteIEND(s);
    }

    public static void WriteBgrPng16(Stream s, byte[] bgr16, int width, int height, int strideBytesPerRow = 0)
    {
        if (bgr16 == null) throw new ArgumentNullException(nameof(bgr16));
        if (strideBytesPerRow <= 0) strideBytesPerRow = width * 3 * 2;

        fixed (byte* p = bgr16)
        {
            WriteBgrPng16(s, (ushort*)p, width, height, strideBytesPerRow);
        }
    }

    public static void WriteRgb16Alpha8_AsRgba8(
        Stream s,
        ushort* rgb16,
        byte* alpha8,
        int width,
        int height,
        int rgbStrideBytesPerRow = 0,
        int alphaStrideBytesPerRow = 0,
        int realDepth = 16)
    {
        if (rgbStrideBytesPerRow <= 0) rgbStrideBytesPerRow = width * 3 * 2;
        if (alphaStrideBytesPerRow <= 0) alphaStrideBytesPerRow = width;

        s.Write(Signature);
        WriteIHDR(s, width, height, 8, (byte)PngColorType.TruecolorWithAlpha);
        WriteIDATRgb16Alpha8_AsRgba8(s, rgb16, alpha8, width, height, rgbStrideBytesPerRow, alphaStrideBytesPerRow, realDepth, bgrInput: false);
        WriteIEND(s);
    }

    public static void WriteRgb16Alpha8_AsRgba8(
        Stream s,
        byte[] rgb16,
        byte[] alpha8,
        int width,
        int height,
        int rgbStrideBytesPerRow = 0,
        int alphaStrideBytesPerRow = 0,
        int realDepth = 16)
    {
        if (rgb16 == null) throw new ArgumentNullException(nameof(rgb16));
        if (alpha8 == null) throw new ArgumentNullException(nameof(alpha8));
        if (rgbStrideBytesPerRow <= 0) rgbStrideBytesPerRow = width * 3 * 2;
        if (alphaStrideBytesPerRow <= 0) alphaStrideBytesPerRow = width;

        fixed (byte* pRgb = rgb16, pAlpha = alpha8)
        {
            WriteRgb16Alpha8_AsRgba8(s, (ushort*)pRgb, pAlpha, width, height, rgbStrideBytesPerRow, alphaStrideBytesPerRow, realDepth);
        }
    }

    public static void WriteBgr16Alpha8_AsRgba8(
        Stream s,
        ushort* bgr16,
        byte* alpha8,
        int width,
        int height,
        int bgrStrideBytesPerRow = 0,
        int alphaStrideBytesPerRow = 0,
        int realDepth = 16)
    {
        if (bgrStrideBytesPerRow <= 0) bgrStrideBytesPerRow = width * 3 * 2;
        if (alphaStrideBytesPerRow <= 0) alphaStrideBytesPerRow = width;

        s.Write(Signature);
        WriteIHDR(s, width, height, 8, (byte)PngColorType.TruecolorWithAlpha);
        WriteIDATRgb16Alpha8_AsRgba8(s, bgr16, alpha8, width, height, bgrStrideBytesPerRow, alphaStrideBytesPerRow, realDepth, bgrInput: true);
        WriteIEND(s);
    }

    public static void WriteBgr16Alpha8_AsRgba8(
        Stream s,
        byte[] bgr16,
        byte[] alpha8,
        int width,
        int height,
        int bgrStrideBytesPerRow = 0,
        int alphaStrideBytesPerRow = 0,
        int realDepth = 16)
    {
        if (bgr16 == null) throw new ArgumentNullException(nameof(bgr16));
        if (alpha8 == null) throw new ArgumentNullException(nameof(alpha8));
        if (bgrStrideBytesPerRow <= 0) bgrStrideBytesPerRow = width * 3 * 2;
        if (alphaStrideBytesPerRow <= 0) alphaStrideBytesPerRow = width;

        fixed (byte* pBgr = bgr16, pAlpha = alpha8)
        {
            WriteBgr16Alpha8_AsRgba8(s, (ushort*)pBgr, pAlpha, width, height, bgrStrideBytesPerRow, alphaStrideBytesPerRow, realDepth);
        }
    }

    #endregion

    #region IHDR / Chunk / CRC

    private static void WriteIHDR(Stream s, int width, int height, byte bitDepth, byte colorType)
    {
        Span<byte> ihdr = stackalloc byte[13];

        BinaryPrimitives.WriteInt32BigEndian(ihdr[0..4], width);
        BinaryPrimitives.WriteInt32BigEndian(ihdr[4..8], height);

        ihdr[8] = bitDepth;
        ihdr[9] = colorType;
        ihdr[10] = 0; // compression
        ihdr[11] = 0; // filter
        ihdr[12] = 0; // interlace

        WriteChunk(s, "IHDR", ihdr);
    }

    private static void WriteIEND(Stream s)
    {
        WriteChunk(s, "IEND", ReadOnlySpan<byte>.Empty);
    }

    private static void WriteChunk(Stream s, string type, ReadOnlySpan<byte> data)
    {
        Span<byte> len = stackalloc byte[4];
        BinaryPrimitives.WriteInt32BigEndian(len, data.Length);
        s.Write(len);

        Span<byte> typeBytes = stackalloc byte[4];
        typeBytes[0] = (byte)type[0];
        typeBytes[1] = (byte)type[1];
        typeBytes[2] = (byte)type[2];
        typeBytes[3] = (byte)type[3];
        s.Write(typeBytes);

        s.Write(data);

        uint crc = UpdateCrc(0xffffffff, typeBytes);
        crc = UpdateCrc(crc, data);
        crc ^= 0xffffffff;

        Span<byte> crcBuf = stackalloc byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(crcBuf, crc);
        s.Write(crcBuf);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static uint UpdateCrc(uint crc, ReadOnlySpan<byte> data)
    {
        foreach (byte b in data)
            crc = CrcTable[(crc ^ b) & 0xff] ^ (crc >> 8);

        return crc;
    }

    private static uint[] CreateCrcTable()
    {
        uint[] table = new uint[256];

        for (uint i = 0; i < 256; i++)
        {
            uint c = i;

            for (int k = 0; k < 8; k++)
                c = ((c & 1) != 0) ? 0xedb88320 ^ (c >> 1) : c >> 1;

            table[i] = c;
        }

        return table;
    }

    #endregion

    #region Gray IDAT

    private static void WriteIDATGray8(Stream s, byte* src, int width, int height, int strideBytesPerRow)
    {
        using var idat = new MemoryStream();
        using var z = new ZLibStream(idat, CompressionLevel.Fastest, true);

        int payloadPerRow = width;
        int rowSize = payloadPerRow + 1;

        byte[] block = ArrayPool<byte>.Shared.Rent(rowSize * BLOCK_ROWS);

        try
        {
            for (int y = 0; y < height; y += BLOCK_ROWS)
            {
                int rows = Math.Min(BLOCK_ROWS, height - y);

                Parallel.For(0, rows, r =>
                {
                    byte* srcRow = src + (y + r) * strideBytesPerRow;
                    byte[] local = ArrayPool<byte>.Shared.Rent(rowSize);

                    try
                    {
                        local[0] = 1; // Sub

                        fixed (byte* pLocal = local)
                        {
                            byte* row = pLocal + 1;
                            Buffer.MemoryCopy(srcRow, row, payloadPerRow, payloadPerRow);
                            ApplySubFilter(row, payloadPerRow, 1);
                        }

                        Buffer.BlockCopy(local, 0, block, r * rowSize, rowSize);
                    }
                    finally
                    {
                        ArrayPool<byte>.Shared.Return(local);
                    }
                });

                z.Write(block, 0, rows * rowSize);
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(block);
        }

        z.Flush();
        WriteChunk(s, "IDAT", idat.ToArray());
    }

    private static void WriteIDATGray16(Stream s, ushort* src, int width, int height, int strideBytesPerRow)
    {
        using var idat = new MemoryStream();
        using var z = new ZLibStream(idat, CompressionLevel.Fastest, true);

        int payloadPerRow = width * 2;
        int rowSize = payloadPerRow + 1;

        byte[] block = ArrayPool<byte>.Shared.Rent(rowSize * BLOCK_ROWS);

        try
        {
            byte* srcBase = (byte*)src;

            for (int y = 0; y < height; y += BLOCK_ROWS)
            {
                int rows = Math.Min(BLOCK_ROWS, height - y);

                Parallel.For(0, rows, r =>
                {
                    ushort* srcRow = (ushort*)(srcBase + (y + r) * strideBytesPerRow);
                    byte[] local = ArrayPool<byte>.Shared.Rent(rowSize);

                    try
                    {
                        local[0] = 1; // Sub

                        fixed (byte* pLocal = local)
                        {
                            byte* row = pLocal + 1;

                            for (int x = 0; x < width; x++)
                            {
                                ushort v = srcRow[x];
                                int di = x * 2;
                                row[di] = (byte)(v >> 8);
                                row[di + 1] = (byte)v;
                            }

                            ApplySubFilter(row, payloadPerRow, 2);
                        }

                        Buffer.BlockCopy(local, 0, block, r * rowSize, rowSize);
                    }
                    finally
                    {
                        ArrayPool<byte>.Shared.Return(local);
                    }
                });

                z.Write(block, 0, rows * rowSize);
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(block);
        }

        z.Flush();
        WriteChunk(s, "IDAT", idat.ToArray());
    }

    private static void WriteIDATGrayAlpha8(
        Stream s,
        byte* gray,
        byte* alpha,
        int width,
        int height,
        int grayStrideBytesPerRow,
        int alphaStrideBytesPerRow)
    {
        using var idat = new MemoryStream();
        using var z = new ZLibStream(idat, CompressionLevel.Fastest, true);

        const int bytesPerPixel = 2; // G + A
        int payloadPerRow = width * bytesPerPixel;
        int rowSize = payloadPerRow + 1;

        byte[] block = ArrayPool<byte>.Shared.Rent(rowSize * BLOCK_ROWS);

        try
        {
            for (int y = 0; y < height; y += BLOCK_ROWS)
            {
                int rows = Math.Min(BLOCK_ROWS, height - y);

                for (int r = 0; r < rows; r++)
                {
                    //Parallel.For(0, rows, r =>
                    //{
                    byte* grayRow = gray + (y + r) * grayStrideBytesPerRow;
                    byte* alphaRow = alpha + (y + r) * alphaStrideBytesPerRow;

                    byte[] local = ArrayPool<byte>.Shared.Rent(rowSize);

                    try
                    {
                        local[0] = 1;

                        fixed (byte* pLocal = local)
                        {
                            byte* row = pLocal + 1;

                            for (int x = 0; x < width; x++)
                            {
                                int di = x * 2;
                                row[di] = grayRow[x];
                                row[di + 1] = alphaRow[x];
                            }

                            ApplySubFilter(row, payloadPerRow, bytesPerPixel);
                        }

                        Buffer.BlockCopy(local, 0, block, r * rowSize, rowSize);
                    }
                    finally
                    {
                        ArrayPool<byte>.Shared.Return(local);
                    }
                    //});
                }

                z.Write(block, 0, rows * rowSize);
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(block);
        }

        z.Flush();
        WriteChunk(s, "IDAT", idat.ToArray());
    }

    private static void WriteIDATGrayAlpha16(
        Stream s,
        ushort* gray16,
        byte* alpha8,
        int width,
        int height,
        int grayStrideBytesPerRow,
        int alphaStrideBytesPerRow)
    {
        using var idat = new MemoryStream();
        using var z = new ZLibStream(idat, CompressionLevel.Fastest, true);

        const int bytesPerPixel = 4; // G16 + A16
        int payloadPerRow = width * bytesPerPixel;
        int rowSize = payloadPerRow + 1;

        byte[] block = ArrayPool<byte>.Shared.Rent(rowSize * BLOCK_ROWS);

        try
        {
            byte* grayBase = (byte*)gray16;

            for (int y = 0; y < height; y += BLOCK_ROWS)
            {
                int rows = Math.Min(BLOCK_ROWS, height - y);

                Parallel.For(0, rows, r =>
                {
                    ushort* grayRow = (ushort*)(grayBase + (y + r) * grayStrideBytesPerRow);
                    byte* alphaRow = alpha8 + (y + r) * alphaStrideBytesPerRow;

                    byte[] local = ArrayPool<byte>.Shared.Rent(rowSize);

                    try
                    {
                        local[0] = 1;

                        fixed (byte* pLocal = local)
                        {
                            byte* row = pLocal + 1;

                            for (int x = 0; x < width; x++)
                            {
                                ushort g = grayRow[x];
                                byte a8 = alphaRow[x];
                                ushort a16 = (ushort)((a8 << 8) | a8);

                                int di = x * 4;
                                row[di] = (byte)(g >> 8);
                                row[di + 1] = (byte)g;
                                row[di + 2] = (byte)(a16 >> 8);
                                row[di + 3] = (byte)a16;
                            }

                            ApplySubFilter(row, payloadPerRow, bytesPerPixel);
                        }

                        Buffer.BlockCopy(local, 0, block, r * rowSize, rowSize);
                    }
                    finally
                    {
                        ArrayPool<byte>.Shared.Return(local);
                    }
                });

                z.Write(block, 0, rows * rowSize);
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(block);
        }

        z.Flush();
        WriteChunk(s, "IDAT", idat.ToArray());
    }

    #endregion

    #region RGB IDAT

    private static void WriteIDATRgb8(Stream s, byte* src, int width, int height, int strideBytesPerRow, bool bgrInput)
    {
        using var idat = new MemoryStream();
        using var z = new ZLibStream(idat, CompressionLevel.Fastest, true);

        const int bytesPerPixel = 3;
        int payloadPerRow = width * bytesPerPixel;
        int rowSize = payloadPerRow + 1;

        byte[] block = ArrayPool<byte>.Shared.Rent(rowSize * BLOCK_ROWS);

        try
        {
            for (int y = 0; y < height; y += BLOCK_ROWS)
            {
                int rows = Math.Min(BLOCK_ROWS, height - y);

                Parallel.For(0, rows, r =>
                {
                    byte* srcRow = src + (y + r) * strideBytesPerRow;
                    byte[] local = ArrayPool<byte>.Shared.Rent(rowSize);

                    try
                    {
                        local[0] = 1;

                        fixed (byte* pLocal = local)
                        {
                            byte* row = pLocal + 1;

                            for (int x = 0; x < width; x++)
                            {
                                int si = x * 3;
                                int di = x * 3;

                                if (bgrInput)
                                {
                                    row[di] = srcRow[si + 2];
                                    row[di + 1] = srcRow[si + 1];
                                    row[di + 2] = srcRow[si];
                                }
                                else
                                {
                                    row[di] = srcRow[si];
                                    row[di + 1] = srcRow[si + 1];
                                    row[di + 2] = srcRow[si + 2];
                                }
                            }

                            ApplySubFilter(row, payloadPerRow, bytesPerPixel);
                        }

                        Buffer.BlockCopy(local, 0, block, r * rowSize, rowSize);
                    }
                    finally
                    {
                        ArrayPool<byte>.Shared.Return(local);
                    }
                });

                z.Write(block, 0, rows * rowSize);
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(block);
        }

        z.Flush();
        WriteChunk(s, "IDAT", idat.ToArray());
    }

    private static void WriteIDATRgbAlpha8(
        Stream s,
        byte* rgb,
        byte* alpha,
        int width,
        int height,
        int rgbStrideBytesPerRow,
        int alphaStrideBytesPerRow,
        bool bgrInput)
    {
        using var idat = new MemoryStream();
        using var z = new ZLibStream(idat, CompressionLevel.Fastest, true);

        const int bytesPerPixel = 4; // RGBA8
        int payloadPerRow = width * bytesPerPixel;
        int rowSize = payloadPerRow + 1;

        byte[] block = ArrayPool<byte>.Shared.Rent(rowSize * BLOCK_ROWS);

        try
        {
            for (int y = 0; y < height; y += BLOCK_ROWS)
            {
                int rows = Math.Min(BLOCK_ROWS, height - y);

                Parallel.For(0, rows, r =>
                {
                    byte* rgbRow = rgb + (y + r) * rgbStrideBytesPerRow;
                    byte* alphaRow = alpha + (y + r) * alphaStrideBytesPerRow;
                    byte[] local = ArrayPool<byte>.Shared.Rent(rowSize);

                    try
                    {
                        local[0] = 1;

                        fixed (byte* pLocal = local)
                        {
                            byte* row = pLocal + 1;

                            for (int x = 0; x < width; x++)
                            {
                                int si = x * 3;
                                int di = x * 4;

                                if (bgrInput)
                                {
                                    row[di] = rgbRow[si + 2];
                                    row[di + 1] = rgbRow[si + 1];
                                    row[di + 2] = rgbRow[si];
                                }
                                else
                                {
                                    row[di] = rgbRow[si];
                                    row[di + 1] = rgbRow[si + 1];
                                    row[di + 2] = rgbRow[si + 2];
                                }

                                row[di + 3] = alphaRow[x];
                            }

                            ApplySubFilter(row, payloadPerRow, bytesPerPixel);
                        }

                        Buffer.BlockCopy(local, 0, block, r * rowSize, rowSize);
                    }
                    finally
                    {
                        ArrayPool<byte>.Shared.Return(local);
                    }
                });

                z.Write(block, 0, rows * rowSize);
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(block);
        }

        z.Flush();
        WriteChunk(s, "IDAT", idat.ToArray());
    }

    private static void WriteIDATRgb16(Stream s, ushort* src, int width, int height, int strideBytesPerRow, bool bgrInput)
    {
        using var idat = new MemoryStream();
        using var z = new ZLibStream(idat, CompressionLevel.Fastest, true);

        const int bytesPerPixel = 6; // R16 G16 B16
        int payloadPerRow = width * bytesPerPixel;
        int rowSize = payloadPerRow + 1;

        byte[] block = ArrayPool<byte>.Shared.Rent(rowSize * BLOCK_ROWS);

        try
        {
            byte* srcBase = (byte*)src;

            for (int y = 0; y < height; y += BLOCK_ROWS)
            {
                int rows = Math.Min(BLOCK_ROWS, height - y);

                Parallel.For(0, rows, r =>
                {
                    ushort* srcRow = (ushort*)(srcBase + (y + r) * strideBytesPerRow);
                    byte[] local = ArrayPool<byte>.Shared.Rent(rowSize);

                    try
                    {
                        local[0] = 1;

                        fixed (byte* pLocal = local)
                        {
                            byte* row = pLocal + 1;

                            for (int x = 0; x < width; x++)
                            {
                                int si = x * 3;
                                int di = x * 6;

                                ushort c0 = srcRow[si];
                                ushort c1 = srcRow[si + 1];
                                ushort c2 = srcRow[si + 2];

                                ushort r16, g16, b16;
                                if (bgrInput)
                                {
                                    r16 = c2;
                                    g16 = c1;
                                    b16 = c0;
                                }
                                else
                                {
                                    r16 = c0;
                                    g16 = c1;
                                    b16 = c2;
                                }

                                row[di] = (byte)(r16 >> 8);
                                row[di + 1] = (byte)r16;
                                row[di + 2] = (byte)(g16 >> 8);
                                row[di + 3] = (byte)g16;
                                row[di + 4] = (byte)(b16 >> 8);
                                row[di + 5] = (byte)b16;
                            }

                            ApplySubFilter(row, payloadPerRow, bytesPerPixel);
                        }

                        Buffer.BlockCopy(local, 0, block, r * rowSize, rowSize);
                    }
                    finally
                    {
                        ArrayPool<byte>.Shared.Return(local);
                    }
                });

                z.Write(block, 0, rows * rowSize);
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(block);
        }

        z.Flush();
        WriteChunk(s, "IDAT", idat.ToArray());
    }

    private static void WriteIDATRgb16Alpha8_AsRgba8(
        Stream s,
        ushort* rgb16,
        byte* alpha8,
        int width,
        int height,
        int rgbStrideBytesPerRow,
        int alphaStrideBytesPerRow,
        int realDepth,
        bool bgrInput)
    {
        using var idat = new MemoryStream();
        using var z = new ZLibStream(idat, CompressionLevel.Fastest, true);

        const int bytesPerPixel = 4; // RGBA8
        int payloadPerRow = width * bytesPerPixel;
        int rowSize = payloadPerRow + 1;

        byte[] block = ArrayPool<byte>.Shared.Rent(rowSize * BLOCK_ROWS);

        int maxValue = realDepth >= 16 ? 65535 : ((1 << realDepth) - 1);
        if (maxValue <= 0) maxValue = 65535;

        try
        {
            byte* rgbBase = (byte*)rgb16;

            for (int y = 0; y < height; y += BLOCK_ROWS)
            {
                int rows = Math.Min(BLOCK_ROWS, height - y);

                Parallel.For(0, rows, r =>
                {
                    ushort* rgbRow = (ushort*)(rgbBase + (y + r) * rgbStrideBytesPerRow);
                    byte* alphaRow = alpha8 + (y + r) * alphaStrideBytesPerRow;
                    byte[] local = ArrayPool<byte>.Shared.Rent(rowSize);

                    try
                    {
                        local[0] = 1;

                        fixed (byte* pLocal = local)
                        {
                            byte* row = pLocal + 1;

                            for (int x = 0; x < width; x++)
                            {
                                int si = x * 3;
                                int di = x * 4;

                                ushort c0 = rgbRow[si];
                                ushort c1 = rgbRow[si + 1];
                                ushort c2 = rgbRow[si + 2];

                                ushort r16, g16, b16;
                                if (bgrInput)
                                {
                                    r16 = c2;
                                    g16 = c1;
                                    b16 = c0;
                                }
                                else
                                {
                                    r16 = c0;
                                    g16 = c1;
                                    b16 = c2;
                                }

                                row[di] = ToByteFromU16(r16, maxValue);
                                row[di + 1] = ToByteFromU16(g16, maxValue);
                                row[di + 2] = ToByteFromU16(b16, maxValue);
                                row[di + 3] = alphaRow[x];
                            }

                            ApplySubFilter(row, payloadPerRow, bytesPerPixel);
                        }

                        Buffer.BlockCopy(local, 0, block, r * rowSize, rowSize);
                    }
                    finally
                    {
                        ArrayPool<byte>.Shared.Return(local);
                    }
                });

                z.Write(block, 0, rows * rowSize);
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(block);
        }

        z.Flush();
        WriteChunk(s, "IDAT", idat.ToArray());
    }

    #endregion

    #region Filters / Helpers

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void ApplySubFilter(byte* row, int byteCount, int bytesPerPixel)
    {
        for (int i = byteCount - 1; i >= bytesPerPixel; i--)
        {
            row[i] = (byte)(row[i] - row[i - bytesPerPixel]);
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static byte ToByteFromU16(ushort v, int maxValue)
    {
        if (v > maxValue) v = (ushort)maxValue;
        return (byte)((v * 255 + (maxValue / 2)) / maxValue);
    }


    private static int GetBytesPerSample(int depth)
    {
        return depth switch
        {
            8 => 1,
            16 => 2,
            _ => throw new NotSupportedException($"Unsupported ImageDepth: {depth}")
        };
    }

    private static int GetRequiredImageBytes(int width, int height, int channels, int depth, int strideBytesPerRow)
    {
        if (width <= 0 || height <= 0 || channels <= 0)
            throw new ArgumentException("Invalid image size or channels.");

        int bytesPerSample = GetBytesPerSample(depth);

        if (strideBytesPerRow <= 0)
            strideBytesPerRow = width * channels * bytesPerSample;

        return strideBytesPerRow * height;
    }

    private static int GetRequiredAlphaBytes(int width, int height)
    {
        if (width <= 0 || height <= 0)
            throw new ArgumentException("Invalid image size.");

        return width * height;
    }

    private static void ValidateManagedBytes(byte[]? bytes, int requiredBytes, string paramName)
    {
        if (bytes == null)
            throw new ArgumentNullException(paramName);

        if (bytes.Length < requiredBytes)
            throw new ArgumentException(
                $"{paramName} length is not enough. Need at least {requiredBytes}, actual: {bytes.Length}.",
                paramName);
    }

    private static bool HasPointerMemory(ImageMemoryMode mode)
    {
        return mode == ImageMemoryMode.Owned || mode == ImageMemoryMode.Borrowed;
    }

    private static bool HasManagedMemory(ImageMemoryMode mode)
    {
        return mode == ImageMemoryMode.Managed;
    }

    private static unsafe void WithImagePointer(
    ImageMemoryMode memoryMode,
    IntPtr imagePtr,
    byte[]? imageBytes,
    int requiredBytes,
    BytePtrAction action)
    {
        if (action == null) throw new ArgumentNullException(nameof(action));

        if (HasManagedMemory(memoryMode))
        {
            ValidateManagedBytes(imageBytes, requiredBytes, nameof(imageBytes));

            fixed (byte* p = imageBytes)
            {
                action(p);
            }

            return;
        }

        if (HasPointerMemory(memoryMode))
        {
            if (imagePtr == IntPtr.Zero)
                throw new ArgumentException("Image pointer is null.", nameof(imagePtr));

            action((byte*)imagePtr);
            return;
        }

        throw new NotSupportedException($"Unsupported ImageMemoryMode: {memoryMode}");
    }

    private static unsafe void WithOptionalAlphaPointer(
    ImageMemoryMode alphaMemoryMode,
    IntPtr alphaPtr,
    byte[]? alphaBytes,
    int requiredAlphaBytes,
    BytePtrAction action)
    {
        if (action == null) throw new ArgumentNullException(nameof(action));

        bool hasManaged = HasManagedMemory(alphaMemoryMode) && alphaBytes != null;
        bool hasPointer = HasPointerMemory(alphaMemoryMode) && alphaPtr != IntPtr.Zero;

        if (!hasManaged && !hasPointer)
        {
            action(null);
            return;
        }

        if (hasManaged)
        {
            ValidateManagedBytes(alphaBytes, requiredAlphaBytes, nameof(alphaBytes));

            fixed (byte* pAlpha = alphaBytes)
            {
                action(pAlpha);
            }

            return;
        }

        action((byte*)alphaPtr);
    }

    #endregion

    private unsafe delegate void BytePtrAction(byte* ptr);
}
using System;
using System.Buffers;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

public static unsafe class PngDecoder
{
    private static readonly byte[] PngSignature = new byte[]
    {
        137, 80, 78, 71, 13, 10, 26, 10
    };

    private const byte ColorTypeGray = 0;
    private const byte ColorTypeRgb = 2;
    private const byte ColorTypeGrayAlpha = 4;
    private const byte ColorTypeRgba = 6;

    private sealed class PngHeader
    {
        public int Width;
        public int Height;
        public byte BitDepth;
        public byte ColorType;
        public byte CompressionMethod;
        public byte FilterMethod;
        public byte InterlaceMethod;
    }

    private sealed class DecodedPngRaw
    {
        public required PngHeader Header;
        public required byte[] RawScanlines;
    }

    /// <summary>
    /// 自动解码：
    /// Gray / GrayAlpha -> ImageDataDto
    /// RGB / RGBA -> ImageColorDto
    /// </summary>
    public static object Decode(Stream input)
    {
        if (input == null) throw new ArgumentNullException(nameof(input));

        DecodedPngRaw raw = DecodeRaw(input);

        return raw.Header.ColorType switch
        {
            ColorTypeGray => MapGrayToImageDataDto(raw),
            ColorTypeGrayAlpha => MapGrayAlphaToImageDataDto(raw),
            ColorTypeRgb => MapRgbToImageColorDto(raw),
            ColorTypeRgba => MapRgbaToImageColorDto(raw),
            _ => throw new NotSupportedException($"Unsupported color type: {raw.Header.ColorType}")
        };
    }

    /// <summary>
    /// 只允许输出 ImageDataDto
    /// 仅支持 Gray / GrayAlpha
    /// </summary>
    public static ImageDataDto DecodeImageDataDto(Stream input)
    {
        if (input == null) throw new ArgumentNullException(nameof(input));

        DecodedPngRaw raw = DecodeRaw(input);

        return raw.Header.ColorType switch
        {
            ColorTypeGray => MapGrayToImageDataDto(raw),
            ColorTypeGrayAlpha => MapGrayAlphaToImageDataDto(raw),
            _ => throw new NotSupportedException(
                $"PNG color type {raw.Header.ColorType} cannot be decoded into ImageDataDto.")
        };
    }

    /// <summary>
    /// 只允许输出 ImageColorDto
    /// 仅支持 RGB / RGBA
    /// </summary>
    public static ImageColorDto DecodeImageColorDto(Stream input)
    {
        if (input == null) throw new ArgumentNullException(nameof(input));

        DecodedPngRaw raw = DecodeRaw(input);

        return raw.Header.ColorType switch
        {
            ColorTypeRgb => MapRgbToImageColorDto(raw),
            ColorTypeRgba => MapRgbaToImageColorDto(raw),
            _ => throw new NotSupportedException(
                $"PNG color type {raw.Header.ColorType} cannot be decoded into ImageColorDto.")
        };
    }

    private static DecodedPngRaw DecodeRaw(Stream input)
    {
        VerifySignature(input);

        PngHeader? header = null;
        using MemoryStream idatStream = new MemoryStream();

        while (true)
        {
            int length = ReadInt32BigEndian(input);
            string chunkType = ReadChunkType(input);

            byte[] chunkData = ReadExactly(input, length);
            uint crc = ReadUInt32BigEndian(input);
            _ = crc; // 当前先不校验 CRC，后面你要的话可以补

            switch (chunkType)
            {
                case "IHDR":
                    if (header != null)
                        throw new InvalidDataException("Duplicate IHDR chunk.");

                    header = ParseIHDR(chunkData);
                    ValidateHeader(header);
                    break;

                case "IDAT":
                    if (header == null)
                        throw new InvalidDataException("IDAT appears before IHDR.");

                    idatStream.Write(chunkData, 0, chunkData.Length);
                    break;

                case "IEND":
                    if (header == null)
                        throw new InvalidDataException("IEND appears before IHDR.");

                    byte[] decompressed = InflateIdat(idatStream.ToArray());
                    byte[] raw = UnfilterAllScanlines(header, decompressed);

                    return new DecodedPngRaw
                    {
                        Header = header,
                        RawScanlines = raw
                    };

                default:
                    // 其他 chunk 先跳过
                    break;
            }
        }
    }

    private static void VerifySignature(Stream input)
    {
        byte[] sig = ReadExactly(input, 8);

        for (int i = 0; i < 8; i++)
        {
            if (sig[i] != PngSignature[i])
                throw new InvalidDataException("Invalid PNG signature.");
        }
    }

    private static PngHeader ParseIHDR(byte[] data)
    {
        if (data.Length != 13)
            throw new InvalidDataException("IHDR length must be 13.");

        return new PngHeader
        {
            Width = BinaryPrimitives.ReadInt32BigEndian(data.AsSpan(0, 4)),
            Height = BinaryPrimitives.ReadInt32BigEndian(data.AsSpan(4, 4)),
            BitDepth = data[8],
            ColorType = data[9],
            CompressionMethod = data[10],
            FilterMethod = data[11],
            InterlaceMethod = data[12]
        };
    }

    private static void ValidateHeader(PngHeader h)
    {
        if (h.Width <= 0 || h.Height <= 0)
            throw new InvalidDataException("Invalid PNG size.");

        if (h.CompressionMethod != 0)
            throw new NotSupportedException($"Unsupported PNG compression method: {h.CompressionMethod}");

        if (h.FilterMethod != 0)
            throw new NotSupportedException($"Unsupported PNG filter method: {h.FilterMethod}");

        if (h.InterlaceMethod != 0)
            throw new NotSupportedException("Adam7 interlaced PNG is not supported.");

        if (h.BitDepth != 8 && h.BitDepth != 16)
            throw new NotSupportedException($"Unsupported bit depth: {h.BitDepth}");

        if (h.ColorType != ColorTypeGray &&
            h.ColorType != ColorTypeRgb &&
            h.ColorType != ColorTypeGrayAlpha &&
            h.ColorType != ColorTypeRgba)
        {
            throw new NotSupportedException($"Unsupported color type: {h.ColorType}");
        }
    }

    private static byte[] InflateIdat(byte[] compressed)
    {
        using MemoryStream src = new MemoryStream(compressed);
        using ZLibStream z = new ZLibStream(src, CompressionMode.Decompress);
        using MemoryStream dst = new MemoryStream();
        z.CopyTo(dst);
        return dst.ToArray();
    }

    private static byte[] UnfilterAllScanlines(PngHeader header, byte[] decompressed)
    {
        int bytesPerPixel = GetBytesPerPixel(header.ColorType, header.BitDepth);
        int scanlineBytes = GetScanlineBytes(header.Width, header.ColorType, header.BitDepth);
        int expectedBytes = header.Height * (1 + scanlineBytes);

        if (decompressed.Length < expectedBytes)
            throw new InvalidDataException(
                $"Decompressed IDAT too short. Expected at least {expectedBytes}, actual {decompressed.Length}.");

        byte[] raw = new byte[header.Height * scanlineBytes];

        Span<byte> prevRow = scanlineBytes <= 1024 * 1024
            ? stackalloc byte[0]
            : Span<byte>.Empty;

        byte[]? prevRowArray = null;
        if (scanlineBytes > 0)
        {
            prevRowArray = new byte[scanlineBytes];
            prevRow = prevRowArray;
        }

        int srcOffset = 0;
        int dstOffset = 0;

        for (int y = 0; y < header.Height; y++)
        {
            byte filterType = decompressed[srcOffset];
            srcOffset++;

            ReadOnlySpan<byte> filtered = decompressed.AsSpan(srcOffset, scanlineBytes);
            Span<byte> current = raw.AsSpan(dstOffset, scanlineBytes);

            UnfilterScanline(filterType, current, filtered, prevRow, bytesPerPixel);

            current.CopyTo(prevRow);

            srcOffset += scanlineBytes;
            dstOffset += scanlineBytes;
        }

        return raw;
    }

    private static void UnfilterScanline(
        byte filterType,
        Span<byte> current,
        ReadOnlySpan<byte> filtered,
        ReadOnlySpan<byte> prior,
        int bytesPerPixel)
    {
        switch (filterType)
        {
            case 0: // None
                filtered.CopyTo(current);
                break;

            case 1: // Sub
                for (int i = 0; i < current.Length; i++)
                {
                    byte left = i >= bytesPerPixel ? current[i - bytesPerPixel] : (byte)0;
                    current[i] = (byte)(filtered[i] + left);
                }
                break;

            case 2: // Up
                for (int i = 0; i < current.Length; i++)
                {
                    byte up = prior.IsEmpty ? (byte)0 : prior[i];
                    current[i] = (byte)(filtered[i] + up);
                }
                break;

            case 3: // Average
                for (int i = 0; i < current.Length; i++)
                {
                    byte left = i >= bytesPerPixel ? current[i - bytesPerPixel] : (byte)0;
                    byte up = prior.IsEmpty ? (byte)0 : prior[i];
                    current[i] = (byte)(filtered[i] + ((left + up) >> 1));
                }
                break;

            case 4: // Paeth
                for (int i = 0; i < current.Length; i++)
                {
                    byte left = i >= bytesPerPixel ? current[i - bytesPerPixel] : (byte)0;
                    byte up = prior.IsEmpty ? (byte)0 : prior[i];
                    byte upLeft = (i >= bytesPerPixel && !prior.IsEmpty) ? prior[i - bytesPerPixel] : (byte)0;
                    current[i] = (byte)(filtered[i] + PaethPredictor(left, up, upLeft));
                }
                break;

            default:
                throw new InvalidDataException($"Unsupported PNG filter type: {filterType}");
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static byte PaethPredictor(byte a, byte b, byte c)
    {
        int p = a + b - c;
        int pa = Math.Abs(p - a);
        int pb = Math.Abs(p - b);
        int pc = Math.Abs(p - c);

        if (pa <= pb && pa <= pc) return a;
        if (pb <= pc) return b;
        return c;
    }

    private static int GetChannels(byte colorType)
    {
        return colorType switch
        {
            ColorTypeGray => 1,
            ColorTypeRgb => 3,
            ColorTypeGrayAlpha => 2,
            ColorTypeRgba => 4,
            _ => throw new NotSupportedException($"Unsupported color type: {colorType}")
        };
    }

    private static int GetBytesPerPixel(byte colorType, byte bitDepth)
    {
        if (bitDepth != 8 && bitDepth != 16)
            throw new NotSupportedException($"Unsupported bit depth: {bitDepth}");

        int channels = GetChannels(colorType);
        int bytesPerSample = bitDepth / 8;
        return channels * bytesPerSample;
    }

    private static int GetScanlineBytes(int width, byte colorType, byte bitDepth)
    {
        checked
        {
            return width * GetBytesPerPixel(colorType, bitDepth);
        }
    }

    #region Map to ImageDataDto

    private static ImageDataDto MapGrayToImageDataDto(DecodedPngRaw raw)
    {
        return raw.Header.BitDepth switch
        {
            8 => MapGray8ToImageDataDto(raw.Header.Width, raw.Header.Height, raw.RawScanlines),
            16 => MapGray16ToImageDataDto(raw.Header.Width, raw.Header.Height, raw.RawScanlines),
            _ => throw new NotSupportedException()
        };
    }

    private static ImageDataDto MapGrayAlphaToImageDataDto(DecodedPngRaw raw)
    {
        return raw.Header.BitDepth switch
        {
            8 => MapGrayAlpha8ToImageDataDto(raw.Header.Width, raw.Header.Height, raw.RawScanlines),
            16 => MapGrayAlpha16ToImageDataDto(raw.Header.Width, raw.Header.Height, raw.RawScanlines),
            _ => throw new NotSupportedException()
        };
    }

    private static ImageDataDto MapGray8ToImageDataDto(int width, int height, byte[] raw)
    {
        int stride = width;
        nuint totalBytes = (nuint)(stride * height);

        byte* dst = (byte*)NativeMemory.Alloc(totalBytes);

        fixed (byte* src = raw)
        {
            Buffer.MemoryCopy(src, dst, totalBytes, totalBytes);
        }

        return new ImageDataDto
        {
            ImageWidth = width,
            ImageHeight = height,
            ImageDepth = 8,
            RealDepth = 8,
            Image = (IntPtr)dst,
            Alpha = IntPtr.Zero,
            ImageChannel = 1,
            StrideBytesPerRow = stride,
            ImageMemoryMode = ImageMemoryMode.Owned,
            AlphaMemoryMode = ImageMemoryMode.None
        };
    }

    private static ImageDataDto MapGray16ToImageDataDto(int width, int height, byte[] raw)
    {
        int stride = width * 2;
        nuint totalBytes = (nuint)(stride * height);

        byte* dst = (byte*)NativeMemory.Alloc(totalBytes);

        fixed (byte* src = raw)
        {
            Buffer.MemoryCopy(src, dst, totalBytes, totalBytes);
        }

        return new ImageDataDto
        {
            ImageWidth = width,
            ImageHeight = height,
            ImageDepth = 16,
            RealDepth = 16,
            Image = (IntPtr)dst,
            Alpha = IntPtr.Zero,
            ImageChannel = 1,
            StrideBytesPerRow = stride,
            ImageMemoryMode = ImageMemoryMode.Owned,
            AlphaMemoryMode = ImageMemoryMode.None
        };
    }

    private static ImageDataDto MapGrayAlpha8ToImageDataDto(int width, int height, byte[] raw)
    {
        int grayStride = width;
        int alphaStride = width;

        byte* gray = (byte*)NativeMemory.Alloc((nuint)(grayStride * height));
        byte* alpha = (byte*)NativeMemory.Alloc((nuint)(alphaStride * height));

        fixed (byte* srcBase = raw)
        {
            for (int y = 0; y < height; y++)
            {
                byte* srcRow = srcBase + y * width * 2;
                byte* grayRow = gray + y * grayStride;
                byte* alphaRow = alpha + y * alphaStride;

                for (int x = 0; x < width; x++)
                {
                    int si = x * 2;
                    grayRow[x] = srcRow[si];
                    alphaRow[x] = srcRow[si + 1];
                }
            }
        }

        return new ImageDataDto
        {
            ImageWidth = width,
            ImageHeight = height,
            ImageDepth = 8,
            RealDepth = 8,
            Image = (IntPtr)gray,
            Alpha = (IntPtr)alpha,
            ImageChannel = 1,
            StrideBytesPerRow = grayStride,
            ImageMemoryMode = ImageMemoryMode.Owned,
            AlphaMemoryMode = ImageMemoryMode.Owned
        };
    }

    private static ImageDataDto MapGrayAlpha16ToImageDataDto(int width, int height, byte[] raw)
    {
        int grayStride = width * 2;
        int alphaStride = width;

        byte* gray = (byte*)NativeMemory.Alloc((nuint)(grayStride * height));
        byte* alpha = (byte*)NativeMemory.Alloc((nuint)(alphaStride * height));

        fixed (byte* srcBase = raw)
        {
            for (int y = 0; y < height; y++)
            {
                byte* srcRow = srcBase + y * width * 4;
                byte* grayRow = gray + y * grayStride;
                byte* alphaRow = alpha + y * alphaStride;

                for (int x = 0; x < width; x++)
                {
                    int si = x * 4;
                    int gi = x * 2;

                    grayRow[gi] = srcRow[si];
                    grayRow[gi + 1] = srcRow[si + 1];

                    // Alpha16 -> Alpha8，取高字节
                    alphaRow[x] = srcRow[si + 2];
                }
            }
        }

        return new ImageDataDto
        {
            ImageWidth = width,
            ImageHeight = height,
            ImageDepth = 16,
            RealDepth = 16,
            Image = (IntPtr)gray,
            Alpha = (IntPtr)alpha,
            ImageChannel = 1,
            StrideBytesPerRow = grayStride,
            ImageMemoryMode = ImageMemoryMode.Owned,
            AlphaMemoryMode = ImageMemoryMode.Owned
        };
    }

    #endregion

    #region Map to ImageColorDto

    private static ImageColorDto MapRgbToImageColorDto(DecodedPngRaw raw)
    {
        return raw.Header.BitDepth switch
        {
            8 => MapRgb8ToImageColorDto(raw.Header.Width, raw.Header.Height, raw.RawScanlines),
            16 => MapRgb16ToImageColorDto(raw.Header.Width, raw.Header.Height, raw.RawScanlines),
            _ => throw new NotSupportedException()
        };
    }

    private static ImageColorDto MapRgbaToImageColorDto(DecodedPngRaw raw)
    {
        return raw.Header.BitDepth switch
        {
            8 => MapRgba8ToImageColorDto(raw.Header.Width, raw.Header.Height, raw.RawScanlines),
            16 => MapRgba16ToImageColorDto(raw.Header.Width, raw.Header.Height, raw.RawScanlines),
            _ => throw new NotSupportedException()
        };
    }

    private static ImageColorDto MapRgb8ToImageColorDto(int width, int height, byte[] raw)
    {
        int stride = width * 3;
        nuint totalBytes = (nuint)(stride * height);

        byte* rgb = (byte*)NativeMemory.Alloc(totalBytes);

        fixed (byte* src = raw)
        {
            Buffer.MemoryCopy(src, rgb, totalBytes, totalBytes);
        }

        return new ImageColorDto
        {
            ImageWidth = width,
            ImageHeight = height,
            ImageDepth = 8,
            RealDepth = 8,
            Image = (IntPtr)rgb,
            Alpha = IntPtr.Zero,
            ImageChannel = 3,
            StrideBytesPerRow = stride,
            ColorSpace = ImageColorSpace.RGB,
            StorageLayout = ImageStorageLayout.Interleaved,
            RgbOrder = ImageRgbOrder.RGB,
            AlphaMode = ImageAlphaMode.None
        };
    }

    private static ImageColorDto MapRgb16ToImageColorDto(int width, int height, byte[] raw)
    {
        int stride = width * 3 * 2;
        nuint totalBytes = (nuint)(stride * height);

        byte* rgb = (byte*)NativeMemory.Alloc(totalBytes);

        fixed (byte* src = raw)
        {
            Buffer.MemoryCopy(src, rgb, totalBytes, totalBytes);
        }

        return new ImageColorDto
        {
            ImageWidth = width,
            ImageHeight = height,
            ImageDepth = 16,
            RealDepth = 16,
            Image = (IntPtr)rgb,
            Alpha = IntPtr.Zero,
            ImageChannel = 3,
            StrideBytesPerRow = stride,
            ColorSpace = ImageColorSpace.RGB,
            StorageLayout = ImageStorageLayout.Interleaved,
            RgbOrder = ImageRgbOrder.RGB,
            AlphaMode = ImageAlphaMode.None
        };
    }

    private static ImageColorDto MapRgba8ToImageColorDto(int width, int height, byte[] raw)
    {
        int rgbStride = width * 3;
        int alphaStride = width;

        byte* rgb = (byte*)NativeMemory.Alloc((nuint)(rgbStride * height));
        byte* alpha = (byte*)NativeMemory.Alloc((nuint)(alphaStride * height));

        fixed (byte* srcBase = raw)
        {
            for (int y = 0; y < height; y++)
            {
                byte* srcRow = srcBase + y * width * 4;
                byte* rgbRow = rgb + y * rgbStride;
                byte* alphaRow = alpha + y * alphaStride;

                for (int x = 0; x < width; x++)
                {
                    int si = x * 4;
                    int di = x * 3;

                    rgbRow[di] = srcRow[si];
                    rgbRow[di + 1] = srcRow[si + 1];
                    rgbRow[di + 2] = srcRow[si + 2];
                    alphaRow[x] = srcRow[si + 3];
                }
            }
        }

        return new ImageColorDto
        {
            ImageWidth = width,
            ImageHeight = height,
            ImageDepth = 8,
            RealDepth = 8,
            Image = (IntPtr)rgb,
            Alpha = (IntPtr)alpha,
            ImageChannel = 3,
            StrideBytesPerRow = rgbStride,
            ColorSpace = ImageColorSpace.RGB,
            StorageLayout = ImageStorageLayout.Interleaved,
            RgbOrder = ImageRgbOrder.RGB,
            AlphaMode = ImageAlphaMode.SeparatePlane8Bit
        };
    }

    private static ImageColorDto MapRgba16ToImageColorDto(int width, int height, byte[] raw)
    {
        int rgbStride = width * 3 * 2;
        int alphaStride = width;

        byte* rgb = (byte*)NativeMemory.Alloc((nuint)(rgbStride * height));
        byte* alpha = (byte*)NativeMemory.Alloc((nuint)(alphaStride * height));

        fixed (byte* srcBase = raw)
        {
            for (int y = 0; y < height; y++)
            {
                byte* srcRow = srcBase + y * width * 8;
                byte* rgbRow = rgb + y * rgbStride;
                byte* alphaRow = alpha + y * alphaStride;

                for (int x = 0; x < width; x++)
                {
                    int si = x * 8;
                    int di = x * 6;

                    // R16 G16 B16 原样保留大端字节排列
                    rgbRow[di] = srcRow[si];
                    rgbRow[di + 1] = srcRow[si + 1];

                    rgbRow[di + 2] = srcRow[si + 2];
                    rgbRow[di + 3] = srcRow[si + 3];

                    rgbRow[di + 4] = srcRow[si + 4];
                    rgbRow[di + 5] = srcRow[si + 5];

                    // A16 -> A8，取高字节
                    alphaRow[x] = srcRow[si + 6];
                }
            }
        }

        return new ImageColorDto
        {
            ImageWidth = width,
            ImageHeight = height,
            ImageDepth = 16,
            RealDepth = 16,
            Image = (IntPtr)rgb,
            Alpha = (IntPtr)alpha,
            ImageChannel = 3,
            StrideBytesPerRow = rgbStride,
            ColorSpace = ImageColorSpace.RGB,
            StorageLayout = ImageStorageLayout.Interleaved,
            RgbOrder = ImageRgbOrder.RGB,
            AlphaMode = ImageAlphaMode.SeparatePlane8Bit
        };
    }

    #endregion

    #region Basic Read Helpers

    private static int ReadInt32BigEndian(Stream s)
    {
        Span<byte> buf = stackalloc byte[4];
        ReadExactly(s, buf);
        return BinaryPrimitives.ReadInt32BigEndian(buf);
    }

    private static uint ReadUInt32BigEndian(Stream s)
    {
        Span<byte> buf = stackalloc byte[4];
        ReadExactly(s, buf);
        return BinaryPrimitives.ReadUInt32BigEndian(buf);
    }

    private static string ReadChunkType(Stream s)
    {
        Span<byte> buf = stackalloc byte[4];
        ReadExactly(s, buf);
        return new string(new[]
        {
            (char)buf[0],
            (char)buf[1],
            (char)buf[2],
            (char)buf[3]
        });
    }

    private static byte[] ReadExactly(Stream s, int length)
    {
        byte[] buffer = new byte[length];
        ReadExactly(s, buffer.AsSpan());
        return buffer;
    }

    private static void ReadExactly(Stream s, Span<byte> buffer)
    {
        int offset = 0;
        while (offset < buffer.Length)
        {
            int read = s.Read(buffer[offset..]);
            if (read <= 0)
                throw new EndOfStreamException();

            offset += read;
        }
    }

    #endregion
}

using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Runtime.InteropServices;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;

public static unsafe class TiffDecoder
{
    private const ushort ByteOrderLittleEndian = 0x4949;
    private const ushort ByteOrderBigEndian = 0x4D4D;
    private const ushort MagicClassicTiff = 42;

    private const ushort TagImageWidth = 256;
    private const ushort TagImageLength = 257;
    private const ushort TagBitsPerSample = 258;
    private const ushort TagCompression = 259;
    private const ushort TagPhotometricInterpretation = 262;
    private const ushort TagStripOffsets = 273;
    private const ushort TagSamplesPerPixel = 277;
    private const ushort TagRowsPerStrip = 278;
    private const ushort TagStripByteCounts = 279;
    private const ushort TagPlanarConfiguration = 284;
    private const ushort TagPredictor = 317;

    private const ushort TypeByte = 1;
    private const ushort TypeAscii = 2;
    private const ushort TypeShort = 3;
    private const ushort TypeLong = 4;

    private const ushort CompressionNone = 1;
    private const ushort CompressionAdobeDeflate = 8;
    private const ushort CompressionDeflate = 32946;
    private const ushort CompressionPackBits = 32773;

    private const ushort PhotometricWhiteIsZero = 0;
    private const ushort PhotometricBlackIsZero = 1;

    private const ushort PlanarConfigurationChunky = 1;

    private const ushort PredictorNone = 1;
    private const ushort PredictorHorizontal = 2;

    public static ImageDataDto DecodeImageDataDto(Stream input)
    {
        if (input == null) throw new ArgumentNullException(nameof(input));
        if (!input.CanSeek) throw new NotSupportedException("TIFF decoding requires a seekable stream.");

        try
        {
            return DecodeCommonCases(input);
        }
        catch (Exception primaryException) when (primaryException is InvalidDataException or NotSupportedException)
        {
            input.Position = 0;

            try
            {
                return DecodeWithImageSharp(input);
            }
            catch (Exception fallbackException)
            {
                throw new InvalidOperationException(
                    $"Failed to decode TIFF with both native decoder and ImageSharp. Native: {primaryException.Message}; Fallback: {fallbackException.Message}",
                    fallbackException);
            }
        }
    }

    private static ImageDataDto DecodeCommonCases(Stream input)
    {
        byte[] fileBytes = ReadAllBytes(input);
        ReadOnlySpan<byte> data = fileBytes;
        if (data.Length < 8)
            throw new InvalidDataException("TIFF file is too small.");

        bool isLittleEndian = ReadByteOrder(data);
        ushort magic = ReadUInt16(data.Slice(2, 2), isLittleEndian);
        if (magic != MagicClassicTiff)
            throw new NotSupportedException("Only classic TIFF is supported by the native decoder.");

        uint ifdOffset = ReadUInt32(data.Slice(4, 4), isLittleEndian);
        if (ifdOffset >= data.Length)
            throw new InvalidDataException("Invalid TIFF IFD offset.");

        Dictionary<ushort, TiffField> fields = ReadFields(data, ifdOffset, isLittleEndian);

        uint width = GetSingleUnsignedValue(fields, data, TagImageWidth, isLittleEndian);
        uint height = GetSingleUnsignedValue(fields, data, TagImageLength, isLittleEndian);
        ushort samplesPerPixel = (ushort)GetUnsignedValueOrDefault(fields, data, TagSamplesPerPixel, 1, isLittleEndian);
        ushort bitsPerSample = (ushort)GetSingleUnsignedValue(fields, data, TagBitsPerSample, isLittleEndian);
        ushort compression = (ushort)GetUnsignedValueOrDefault(fields, data, TagCompression, CompressionNone, isLittleEndian);
        ushort photometric = (ushort)GetUnsignedValueOrDefault(fields, data, TagPhotometricInterpretation, PhotometricBlackIsZero, isLittleEndian);
        ushort planar = (ushort)GetUnsignedValueOrDefault(fields, data, TagPlanarConfiguration, PlanarConfigurationChunky, isLittleEndian);
        ushort predictor = (ushort)GetUnsignedValueOrDefault(fields, data, TagPredictor, PredictorNone, isLittleEndian);

        if (width == 0 || height == 0)
            throw new InvalidDataException("TIFF width/height must be greater than zero.");
        if (samplesPerPixel != 1)
            throw new NotSupportedException($"Only grayscale TIFF with SamplesPerPixel=1 is supported. Actual={samplesPerPixel}.");
        if (bitsPerSample != 8 && bitsPerSample != 16)
            throw new NotSupportedException($"Only 8-bit and 16-bit grayscale TIFF are supported. Actual={bitsPerSample}.");
        if (photometric != PhotometricBlackIsZero && photometric != PhotometricWhiteIsZero)
            throw new NotSupportedException($"Unsupported photometric interpretation: {photometric}.");
        if (planar != PlanarConfigurationChunky)
            throw new NotSupportedException($"Only chunky planar configuration is supported. Actual={planar}.");
        if (compression != CompressionNone &&
            compression != CompressionPackBits &&
            compression != CompressionAdobeDeflate &&
            compression != CompressionDeflate)
            throw new NotSupportedException($"Unsupported TIFF compression: {compression}.");
        if (predictor != PredictorNone && predictor != PredictorHorizontal)
            throw new NotSupportedException($"Unsupported TIFF predictor: {predictor}.");

        uint[] stripOffsets = GetUnsignedValues(fields, data, TagStripOffsets, isLittleEndian);
        uint[] stripByteCounts = GetUnsignedValues(fields, data, TagStripByteCounts, isLittleEndian);
        uint rowsPerStrip = GetUnsignedValueOrDefault(fields, data, TagRowsPerStrip, height, isLittleEndian);

        if (stripOffsets.Length == 0 || stripByteCounts.Length == 0)
            throw new InvalidDataException("TIFF strip metadata is missing.");
        if (stripOffsets.Length != stripByteCounts.Length)
            throw new InvalidDataException("StripOffsets count does not match StripByteCounts count.");

        int bytesPerPixel = bitsPerSample / 8;
        int stride = checked((int)width * bytesPerPixel);
        byte[] pixelBytes = new byte[checked(stride * (int)height)];

        int destOffset = 0;
        int writtenRows = 0;

        for (int stripIndex = 0; stripIndex < stripOffsets.Length; stripIndex++)
        {
            uint stripOffset = stripOffsets[stripIndex];
            uint stripByteCount = stripByteCounts[stripIndex];
            int stripRows = (int)Math.Min(rowsPerStrip, height - (uint)writtenRows);
            int expectedBytes = checked(stripRows * stride);

            if (stripOffset + stripByteCount > data.Length)
                throw new InvalidDataException("TIFF strip range is outside the file.");

            ReadOnlySpan<byte> stripData = data.Slice((int)stripOffset, (int)stripByteCount);
            byte[] decodedStrip = compression switch
            {
                CompressionNone => stripData.ToArray(),
                CompressionPackBits => DecodePackBits(stripData, expectedBytes),
                CompressionAdobeDeflate => DecodeDeflate(stripData, expectedBytes),
                CompressionDeflate => DecodeDeflate(stripData, expectedBytes),
                _ => throw new NotSupportedException($"Unsupported TIFF compression: {compression}.")
            };

            if (decodedStrip.Length < expectedBytes)
                throw new InvalidDataException("Decoded strip is shorter than expected.");

            if (predictor == PredictorHorizontal)
                ApplyHorizontalPredictor(decodedStrip, stripRows, (int)width, bitsPerSample);

            Buffer.BlockCopy(decodedStrip, 0, pixelBytes, destOffset, expectedBytes);
            destOffset += expectedBytes;
            writtenRows += stripRows;
        }

        if (photometric == PhotometricWhiteIsZero)
            InvertGrayscale(pixelBytes, bitsPerSample);

        if (bitsPerSample == 16 && !isLittleEndian)
            ConvertBigEndian16ToLittleEndian(pixelBytes);

        return CreateUnmanagedImage(pixelBytes, (int)width, (int)height, bitsPerSample, stride);
    }

    private static ImageDataDto DecodeWithImageSharp(Stream input)
    {
        ImageInfo? info = Image.Identify(input);
        if (info == null)
            throw new InvalidDataException("Failed to identify TIFF image.");

        int bitsPerPixel = info.PixelType.BitsPerPixel;
        input.Position = 0;

        return bitsPerPixel switch
        {
            8 => DecodeGray8WithImageSharp(input),
            16 => DecodeGray16WithImageSharp(input),
            _ => throw new NotSupportedException(
                $"Only grayscale 8-bit or 16-bit TIFF images are supported. BitsPerPixel={bitsPerPixel}.")
        };
    }

    private static ImageDataDto DecodeGray8WithImageSharp(Stream input)
    {
        using Image<L8> image = Image.Load<L8>(input);
        byte[] pixels = new byte[checked(image.Width * image.Height)];
        image.CopyPixelDataTo(pixels);
        return CreateUnmanagedImage(pixels, image.Width, image.Height, 8, image.Width);
    }

    private static ImageDataDto DecodeGray16WithImageSharp(Stream input)
    {
        using Image<L16> image = Image.Load<L16>(input);
        L16[] pixels = new L16[checked(image.Width * image.Height)];
        image.CopyPixelDataTo(pixels);

        ushort[] packedValues = new ushort[pixels.Length];
        for (int i = 0; i < pixels.Length; i++)
        {
            packedValues[i] = pixels[i].PackedValue;
        }

        byte[] pixelBytes = new byte[packedValues.Length * sizeof(ushort)];
        Buffer.BlockCopy(packedValues, 0, pixelBytes, 0, pixelBytes.Length);
        return CreateUnmanagedImage(pixelBytes, image.Width, image.Height, 16, image.Width * sizeof(ushort));
    }

    private static Dictionary<ushort, TiffField> ReadFields(ReadOnlySpan<byte> data, uint ifdOffset, bool isLittleEndian)
    {
        if (ifdOffset + 2 > data.Length)
            throw new InvalidDataException("Invalid TIFF IFD entry count offset.");

        ushort entryCount = ReadUInt16(data.Slice((int)ifdOffset, 2), isLittleEndian);
        int entriesOffset = checked((int)ifdOffset + 2);
        int entriesBytes = checked(entryCount * 12);
        if (entriesOffset + entriesBytes > data.Length)
            throw new InvalidDataException("TIFF IFD entries exceed file size.");

        Dictionary<ushort, TiffField> fields = [];
        for (int i = 0; i < entryCount; i++)
        {
            int offset = entriesOffset + (i * 12);
            ushort tag = ReadUInt16(data.Slice(offset, 2), isLittleEndian);
            ushort type = ReadUInt16(data.Slice(offset + 2, 2), isLittleEndian);
            uint count = ReadUInt32(data.Slice(offset + 4, 4), isLittleEndian);
            uint valueOffset = ReadUInt32(data.Slice(offset + 8, 4), isLittleEndian);

            fields[tag] = new TiffField(tag, type, count, valueOffset);
        }

        return fields;
    }

    private static uint GetUnsignedValueOrDefault(
        IReadOnlyDictionary<ushort, TiffField> fields,
        ReadOnlySpan<byte> data,
        ushort tag,
        uint defaultValue,
        bool isLittleEndian)
    {
        return fields.TryGetValue(tag, out TiffField field)
            ? GetSingleUnsignedValue(field, data, isLittleEndian)
            : defaultValue;
    }

    private static uint GetSingleUnsignedValue(
        IReadOnlyDictionary<ushort, TiffField> fields,
        ReadOnlySpan<byte> data,
        ushort tag,
        bool isLittleEndian)
    {
        if (!fields.TryGetValue(tag, out TiffField field))
            throw new InvalidDataException($"Required TIFF tag {tag} is missing.");

        return GetSingleUnsignedValue(field, data, isLittleEndian);
    }

    private static uint GetSingleUnsignedValue(TiffField field, ReadOnlySpan<byte> data, bool isLittleEndian)
    {
        uint[] values = GetUnsignedValues(field, data, isLittleEndian);
        if (values.Length != 1)
            throw new NotSupportedException($"TIFF tag {field.Tag} must have exactly one value.");

        return values[0];
    }

    private static uint[] GetUnsignedValues(
        IReadOnlyDictionary<ushort, TiffField> fields,
        ReadOnlySpan<byte> data,
        ushort tag,
        bool isLittleEndian)
    {
        if (!fields.TryGetValue(tag, out TiffField field))
            throw new InvalidDataException($"Required TIFF tag {tag} is missing.");

        return GetUnsignedValues(field, data, isLittleEndian);
    }

    private static uint[] GetUnsignedValues(TiffField field, ReadOnlySpan<byte> data, bool isLittleEndian)
    {
        int typeSize = GetTypeSize(field.Type);
        if (typeSize == 0)
            throw new NotSupportedException($"Unsupported TIFF field type: {field.Type}.");

        int totalBytes = checked((int)field.Count * typeSize);
        uint[] values = new uint[field.Count];
        for (int i = 0; i < values.Length; i++)
        {
            int offset = i * typeSize;
            values[i] = field.Type switch
            {
                TypeByte => totalBytes <= 4
                    ? ReadInlineByte(field.ValueOffset, offset, isLittleEndian)
                    : GetValueSpan(data, field.ValueOffset, totalBytes)[offset],
                TypeShort => totalBytes <= 4
                    ? ReadInlineUInt16(field.ValueOffset, offset, isLittleEndian)
                    : ReadUInt16(GetValueSpan(data, field.ValueOffset, totalBytes).Slice(offset, 2), isLittleEndian),
                TypeLong => totalBytes <= 4
                    ? field.ValueOffset
                    : ReadUInt32(GetValueSpan(data, field.ValueOffset, totalBytes).Slice(offset, 4), isLittleEndian),
                TypeAscii => totalBytes <= 4
                    ? ReadInlineByte(field.ValueOffset, offset, isLittleEndian)
                    : GetValueSpan(data, field.ValueOffset, totalBytes)[offset],
                _ => throw new NotSupportedException($"Unsupported TIFF field type: {field.Type}.")
            };
        }

        return values;
    }

    private static ReadOnlySpan<byte> GetValueSpan(ReadOnlySpan<byte> data, uint valueOffset, int totalBytes)
    {
        if (valueOffset + totalBytes > data.Length)
            throw new InvalidDataException("TIFF field data is outside the file.");

        return data.Slice((int)valueOffset, totalBytes);
    }

    private static int GetTypeSize(ushort type)
    {
        return type switch
        {
            TypeByte => 1,
            TypeAscii => 1,
            TypeShort => 2,
            TypeLong => 4,
            _ => 0
        };
    }

    private static bool ReadByteOrder(ReadOnlySpan<byte> data)
    {
        ushort marker = BinaryPrimitives.ReadUInt16LittleEndian(data.Slice(0, 2));
        return marker switch
        {
            ByteOrderLittleEndian => true,
            ByteOrderBigEndian => false,
            _ => throw new InvalidDataException("Invalid TIFF byte order marker.")
        };
    }

    private static ushort ReadUInt16(ReadOnlySpan<byte> data, bool isLittleEndian)
    {
        return isLittleEndian
            ? BinaryPrimitives.ReadUInt16LittleEndian(data)
            : BinaryPrimitives.ReadUInt16BigEndian(data);
    }

    private static uint ReadUInt32(ReadOnlySpan<byte> data, bool isLittleEndian)
    {
        return isLittleEndian
            ? BinaryPrimitives.ReadUInt32LittleEndian(data)
            : BinaryPrimitives.ReadUInt32BigEndian(data);
    }

    private static byte ReadInlineByte(uint valueOffset, int byteOffset, bool isLittleEndian)
    {
        int shift = isLittleEndian ? (byteOffset * 8) : ((3 - byteOffset) * 8);
        return (byte)((valueOffset >> shift) & 0xFF);
    }

    private static ushort ReadInlineUInt16(uint valueOffset, int byteOffset, bool isLittleEndian)
    {
        return isLittleEndian
            ? (ushort)((valueOffset >> (byteOffset * 8)) & 0xFFFF)
            : (ushort)((valueOffset >> ((2 - byteOffset) * 8)) & 0xFFFF);
    }

    private static byte[] DecodePackBits(ReadOnlySpan<byte> encoded, int expectedBytes)
    {
        byte[] decoded = new byte[expectedBytes];
        int src = 0;
        int dst = 0;

        while (src < encoded.Length && dst < expectedBytes)
        {
            sbyte header = unchecked((sbyte)encoded[src++]);
            if (header >= 0)
            {
                int literalCount = header + 1;
                if (src + literalCount > encoded.Length || dst + literalCount > expectedBytes)
                    throw new InvalidDataException("Invalid PackBits literal run.");

                encoded.Slice(src, literalCount).CopyTo(decoded.AsSpan(dst, literalCount));
                src += literalCount;
                dst += literalCount;
            }
            else if (header != -128)
            {
                if (src >= encoded.Length)
                    throw new InvalidDataException("Invalid PackBits repeat run.");

                int repeatCount = 1 - header;
                if (dst + repeatCount > expectedBytes)
                    throw new InvalidDataException("Invalid PackBits output length.");

                byte value = encoded[src++];
                decoded.AsSpan(dst, repeatCount).Fill(value);
                dst += repeatCount;
            }
        }

        if (dst != expectedBytes)
            throw new InvalidDataException("PackBits decoded byte count does not match the expected size.");

        return decoded;
    }

    private static byte[] DecodeDeflate(ReadOnlySpan<byte> encoded, int expectedBytes)
    {
        using MemoryStream source = new(encoded.ToArray(), writable: false);
        using ZLibStream zlib = new(source, CompressionMode.Decompress, leaveOpen: false);
        using MemoryStream decoded = new(expectedBytes);
        zlib.CopyTo(decoded);

        byte[] result = decoded.ToArray();
        if (result.Length != expectedBytes)
            throw new InvalidDataException($"Deflate decoded byte count mismatch. Expected={expectedBytes}, Actual={result.Length}.");

        return result;
    }

    private static void ApplyHorizontalPredictor(byte[] stripBytes, int rowCount, int width, int bitsPerSample)
    {
        int bytesPerPixel = bitsPerSample / 8;
        int stride = width * bytesPerPixel;

        if (bitsPerSample == 8)
        {
            for (int y = 0; y < rowCount; y++)
            {
                int rowOffset = y * stride;
                for (int x = 1; x < width; x++)
                {
                    int currentOffset = rowOffset + x;
                    stripBytes[currentOffset] = unchecked((byte)(stripBytes[currentOffset] + stripBytes[currentOffset - 1]));
                }
            }

            return;
        }

        for (int y = 0; y < rowCount; y++)
        {
            int rowOffset = y * stride;
            for (int x = 1; x < width; x++)
            {
                int currentOffset = rowOffset + (x * 2);
                ushort previous = BinaryPrimitives.ReadUInt16LittleEndian(stripBytes.AsSpan(currentOffset - 2, 2));
                ushort current = BinaryPrimitives.ReadUInt16LittleEndian(stripBytes.AsSpan(currentOffset, 2));
                ushort restored = unchecked((ushort)(current + previous));
                BinaryPrimitives.WriteUInt16LittleEndian(stripBytes.AsSpan(currentOffset, 2), restored);
            }
        }
    }

    private static void InvertGrayscale(byte[] pixelBytes, int bitsPerSample)
    {
        if (bitsPerSample == 8)
        {
            for (int i = 0; i < pixelBytes.Length; i++)
            {
                pixelBytes[i] = (byte)(255 - pixelBytes[i]);
            }

            return;
        }

        for (int i = 0; i < pixelBytes.Length; i += 2)
        {
            ushort value = BinaryPrimitives.ReadUInt16LittleEndian(pixelBytes.AsSpan(i, 2));
            ushort inverted = (ushort)(ushort.MaxValue - value);
            BinaryPrimitives.WriteUInt16LittleEndian(pixelBytes.AsSpan(i, 2), inverted);
        }
    }

    private static void ConvertBigEndian16ToLittleEndian(byte[] pixelBytes)
    {
        for (int i = 0; i < pixelBytes.Length; i += 2)
        {
            (pixelBytes[i], pixelBytes[i + 1]) = (pixelBytes[i + 1], pixelBytes[i]);
        }
    }

    private static byte[] ReadAllBytes(Stream input)
    {
        input.Position = 0;
        using MemoryStream buffer = new();
        input.CopyTo(buffer);
        return buffer.ToArray();
    }

    private static ImageDataDto CreateUnmanagedImage(byte[] pixelBytes, int width, int height, int bitDepth, int stride)
    {
        byte* dst = (byte*)NativeMemory.Alloc((nuint)pixelBytes.Length);
        fixed (byte* src = pixelBytes)
        {
            Buffer.MemoryCopy(src, dst, pixelBytes.Length, pixelBytes.Length);
        }

        return ImageDataDtoFactory.FromUnmanaged(
            (IntPtr)dst,
            width,
            height,
            bitDepth,
            1,
            strideBytesPerRow: stride,
            realDepth: bitDepth,
            owned: true);
    }

    private readonly record struct TiffField(ushort Tag, ushort Type, uint Count, uint ValueOffset);
}

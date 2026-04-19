using System;
using System.Runtime.InteropServices;

public static unsafe class PseudoColorHelper
{
    public static ImageColorDto GrayToPseudoColor(
        ImageDataDto src,
        ReadOnlySpan<PseudoColorRgb> table,
        bool outputManaged = false)
    {
        if (src == null) throw new ArgumentNullException(nameof(src));
        ImageDataDtoHelper.Validate(src);

        if (src.ImageChannel != 1)
            throw new NotSupportedException("GrayToPseudoColor only supports grayscale ImageDataDto (ImageChannel == 1).");

        if (src.ImageDepth != 8 && src.ImageDepth != 16)
            throw new NotSupportedException("GrayToPseudoColor only supports 8/16-bit grayscale images.");

        if (table.Length != 256)
            throw new ArgumentException("Pseudo color table length must be 256.", nameof(table));

        if (src.HasUnmanagedImage)
        {
            return GrayToPseudoColorFromPointer(
                src,
                src.Image.ToPointer(),
                src.HasUnmanagedAlpha ? src.Alpha.ToPointer() : null,
                table,
                outputManaged);
        }

        fixed (byte* pImage = src.ImageBytes!)
        fixed (byte* pAlpha = src.AlphaBytes ?? Array.Empty<byte>())
        {
            return GrayToPseudoColorFromPointer(
                src,
                pImage,
                src.HasManagedAlpha ? pAlpha : null,
                table,
                outputManaged);
        }
    }

    public static ImageColorDto GrayToPseudoColor(
        ImageDataDto src,
        PseudoColorMapType colorMapType,
        bool outputManaged = false)
    {
        PseudoColorRgb[] table = CreateTable(colorMapType);
        return GrayToPseudoColor(src, table, outputManaged);
    }

    public static PseudoColorRgb[] CreateTable(PseudoColorMapType colorMapType)
    {
        return colorMapType switch
        {
            PseudoColorMapType.Jet => PseudoColorFilterFactory.CreateJetTable(),
            PseudoColorMapType.Hsv => PseudoColorFilterFactory.CreateHsvTable(),
            PseudoColorMapType.Turbo => PseudoColorFilterFactory.CreateTurboTable(),
            PseudoColorMapType.Viridis => PseudoColorFilterFactory.CreateViridisTable(),
            PseudoColorMapType.Inferno => PseudoColorFilterFactory.CreateInfernoTable(),
            PseudoColorMapType.Magma => PseudoColorFilterFactory.CreateMagmaTable(),
            PseudoColorMapType.Cividis => PseudoColorFilterFactory.CreateCividisTable(),
            _ => throw new ArgumentOutOfRangeException(nameof(colorMapType))
        };
    }

    private static ImageColorDto GrayToPseudoColorFromPointer(
        ImageDataDto src,
        void* srcImagePtr,
        void* srcAlphaPtr,
        ReadOnlySpan<PseudoColorRgb> table,
        bool outputManaged)
    {
        int srcStride = ImageDataDtoHelper.GetStrideBytesPerRow(src);
        int srcAlphaStride = ImageDataDtoHelper.GetAlphaStrideBytesPerRow(src);

        int width = src.ImageWidth;
        int height = src.ImageHeight;

        int dstChannels = 3;
        int dstDepth = 8;
        int dstStride = checked(width * dstChannels);
        int dstImageBytes = checked(dstStride * height);
        int dstAlphaBytes = src.HasAnyAlpha ? checked(width * height) : 0;

        IntPtr dstImage = IntPtr.Zero;
        IntPtr dstAlpha = IntPtr.Zero;
        byte[]? dstImageManaged = null;
        byte[]? dstAlphaManaged = null;

        try
        {
            if (outputManaged)
            {
                dstImageManaged = new byte[dstImageBytes];
                if (dstAlphaBytes > 0)
                    dstAlphaManaged = new byte[dstAlphaBytes];

                fixed (byte* pDstImage = dstImageManaged)
                fixed (byte* pDstAlpha = dstAlphaManaged ?? Array.Empty<byte>())
                {
                    ApplyPseudoColorCore(
                        srcImagePtr,
                        src.ImageDepth,
                        src.RealDepth,
                        width,
                        height,
                        srcStride,
                        pDstImage,
                        dstStride,
                        table);

                    if (srcAlphaPtr != null && dstAlphaManaged != null)
                    {
                        CopyAlphaPlane(
                            (byte*)srcAlphaPtr,
                            width,
                            height,
                            srcAlphaStride,
                            pDstAlpha,
                            width);
                    }
                }
            }
            else
            {
                dstImage = (IntPtr)NativeMemory.Alloc((nuint)dstImageBytes);

                if (dstAlphaBytes > 0)
                    dstAlpha = (IntPtr)NativeMemory.Alloc((nuint)dstAlphaBytes);

                ApplyPseudoColorCore(
                    srcImagePtr,
                    src.ImageDepth,
                    src.RealDepth,
                    width,
                    height,
                    srcStride,
                    (byte*)dstImage,
                    dstStride,
                    table);

                if (srcAlphaPtr != null && dstAlpha != IntPtr.Zero)
                {
                    CopyAlphaPlane(
                        (byte*)srcAlphaPtr,
                        width,
                        height,
                        srcAlphaStride,
                        (byte*)dstAlpha,
                        width);
                }
            }

            return new ImageColorDto
            {
                ImageWidth = width,
                ImageHeight = height,
                ImageDepth = dstDepth,
                RealDepth = 8,
                Image = dstImage,
                ImageBytes = dstImageManaged,
                Alpha = dstAlpha,
                AlphaBytes = dstAlphaManaged,
                ImageChannel = 3,
                StrideBytesPerRow = dstStride,
                ImageMemoryMode = outputManaged ? ImageMemoryMode.Managed : ImageMemoryMode.Owned,
                AlphaMemoryMode = dstAlphaBytes > 0
                    ? (outputManaged ? ImageMemoryMode.Managed : ImageMemoryMode.Owned)
                    : ImageMemoryMode.None,
                ColorSpace = ImageColorSpace.RGB,
                StorageLayout = ImageStorageLayout.Interleaved,
                RgbOrder = ImageRgbOrder.RGB,
                AlphaMode = dstAlphaBytes > 0 ? ImageAlphaMode.SeparatePlane8Bit : ImageAlphaMode.None
            };
        }
        catch
        {
            if (dstImage != IntPtr.Zero)
                NativeMemory.Free(dstImage.ToPointer());

            if (dstAlpha != IntPtr.Zero)
                NativeMemory.Free(dstAlpha.ToPointer());

            throw;
        }
    }

    private static void ApplyPseudoColorCore(
        void* srcImagePtr,
        int srcDepth,
        int realDepth,
        int width,
        int height,
        int srcStride,
        byte* dstImage,
        int dstStride,
        ReadOnlySpan<PseudoColorRgb> table)
    {
        if (srcDepth == 8)
        {
            ApplyPseudoColor8(
                (byte*)srcImagePtr,
                width,
                height,
                srcStride,
                dstImage,
                dstStride,
                table);
            return;
        }

        if (srcDepth == 16)
        {
            ApplyPseudoColor16(
                (ushort*)srcImagePtr,
                width,
                height,
                srcStride / 2,
                dstImage,
                dstStride,
                realDepth <= 0 ? 16 : realDepth,
                table);
            return;
        }

        throw new NotSupportedException("Only 8/16-bit grayscale images are supported.");
    }

    private static void ApplyPseudoColor8(
        byte* srcImage,
        int width,
        int height,
        int srcStride,
        byte* dstImage,
        int dstStride,
        ReadOnlySpan<PseudoColorRgb> table)
    {
        for (int y = 0; y < height; y++)
        {
            byte* srcRow = srcImage + y * srcStride;
            byte* dstRow = dstImage + y * dstStride;

            for (int x = 0; x < width; x++)
            {
                byte gray = srcRow[x];
                PseudoColorRgb c = table[gray];

                int di = x * 3;
                dstRow[di] = c.R;
                dstRow[di + 1] = c.G;
                dstRow[di + 2] = c.B;
            }
        }
    }

    private static void ApplyPseudoColor16(
        ushort* srcImage,
        int width,
        int height,
        int srcStrideU16,
        byte* dstImage,
        int dstStride,
        int realDepth,
        ReadOnlySpan<PseudoColorRgb> table)
    {
        int maxValue = realDepth >= 16 ? 65535 : ((1 << realDepth) - 1);
        if (maxValue <= 0) maxValue = 65535;

        for (int y = 0; y < height; y++)
        {
            ushort* srcRow = srcImage + y * srcStrideU16;
            byte* dstRow = dstImage + y * dstStride;

            for (int x = 0; x < width; x++)
            {
                int v = srcRow[x];
                if (v > maxValue)
                    v = maxValue;

                byte gray8 = (byte)((v * 255 + (maxValue / 2)) / maxValue);
                PseudoColorRgb c = table[gray8];

                int di = x * 3;
                dstRow[di] = c.R;
                dstRow[di + 1] = c.G;
                dstRow[di + 2] = c.B;
            }
        }
    }

    private static void CopyAlphaPlane(
        byte* srcAlpha,
        int width,
        int height,
        int srcAlphaStride,
        byte* dstAlpha,
        int dstAlphaStride)
    {
        for (int y = 0; y < height; y++)
        {
            byte* srcRow = srcAlpha + y * srcAlphaStride;
            byte* dstRow = dstAlpha + y * dstAlphaStride;

            for (int x = 0; x < width; x++)
            {
                dstRow[x] = srcRow[x];
            }
        }
    }

    public static PseudoColorRgb[] CreateJetTable()
    {
        var table = new PseudoColorRgb[256];
        FillJetTable(table);
        return table;
    }

    public static PseudoColorRgb[] CreateHsvTable()
    {
        var table = new PseudoColorRgb[256];
        FillHsvTable(table);
        return table;
    }

    public static PseudoColorRgb[] CreateTurboTable()
    {
        return PseudoColorFilterFactory.CreateTurboTable();
    }

    public static PseudoColorRgb[] CreateViridisTable()
    {
        return PseudoColorFilterFactory.CreateViridisTable();
    }

    public static PseudoColorRgb[] CreateInfernoTable()
    {
        return PseudoColorFilterFactory.CreateInfernoTable();
    }

    public static PseudoColorRgb[] CreateMagmaTable()
    {
        return PseudoColorFilterFactory.CreateMagmaTable();
    }

    public static PseudoColorRgb[] CreateCividisTable()
    {
        return PseudoColorFilterFactory.CreateCividisTable();
    }

    public static void FillJetTable(Span<PseudoColorRgb> table)
    {
        if (table.Length < 256)
            throw new ArgumentException("Table length must be at least 256.", nameof(table));

        for (int i = 0; i < 256; i++)
        {
            double x = i / 255.0;

            double r = Clamp01(1.5 - Math.Abs(4.0 * x - 3.0));
            double g = Clamp01(1.5 - Math.Abs(4.0 * x - 2.0));
            double b = Clamp01(1.5 - Math.Abs(4.0 * x - 1.0));

            table[i] = new PseudoColorRgb(
                ToByte255(r),
                ToByte255(g),
                ToByte255(b));
        }
    }

    public static void FillHsvTable(Span<PseudoColorRgb> table)
    {
        if (table.Length < 256)
            throw new ArgumentException("Table length must be at least 256.", nameof(table));

        for (int i = 0; i < 256; i++)
        {
            double h = (i / 255.0) * 360.0;
            HsvToRgb(h, 1.0, 1.0, out byte r, out byte g, out byte b);
            table[i] = new PseudoColorRgb(r, g, b);
        }
    }


    public static void FillTurboTable(Span<PseudoColorRgb> table)
    {
        if (table.Length < 256)
            throw new ArgumentException("Table length must be at least 256.", nameof(table));


        for (int i = 0; i < 256; i++)
        {
            double x = i / 255.0;

            double r = 0.13572138
                     + 4.61539260 * x
                     - 42.66032258 * x * x
                     + 132.13108234 * x * x * x
                     - 152.94239396 * x * x * x * x
                     + 59.28637943 * x * x * x * x * x;

            double g = 0.09140261
                     + 2.19418839 * x
                     + 4.84296658 * x * x
                     - 14.18503333 * x * x * x
                     + 4.27729857 * x * x * x * x
                     + 2.82956604 * x * x * x * x * x;

            double b = 0.10667330
                     + 12.64194608 * x
                     - 60.58204836 * x * x
                     + 110.36276771 * x * x * x
                     - 89.90310912 * x * x * x * x
                     + 27.34824973 * x * x * x * x * x;

            table[i] = new PseudoColorRgb(
                ToByte255(r),
                ToByte255(g),
                ToByte255(b));
        }
    }


    private static void HsvToRgb(
        double h,
        double s,
        double v,
        out byte r,
        out byte g,
        out byte b)
    {
        h %= 360.0;
        if (h < 0) h += 360.0;

        double c = v * s;
        double x = c * (1.0 - Math.Abs((h / 60.0) % 2.0 - 1.0));
        double m = v - c;

        double rf, gf, bf;

        if (h < 60)
        {
            rf = c; gf = x; bf = 0;
        }
        else if (h < 120)
        {
            rf = x; gf = c; bf = 0;
        }
        else if (h < 180)
        {
            rf = 0; gf = c; bf = x;
        }
        else if (h < 240)
        {
            rf = 0; gf = x; bf = c;
        }
        else if (h < 300)
        {
            rf = x; gf = 0; bf = c;
        }
        else
        {
            rf = c; gf = 0; bf = x;
        }

        r = ToByte255(rf + m);
        g = ToByte255(gf + m);
        b = ToByte255(bf + m);
    }

    private static double Clamp01(double v)
    {
        if (v < 0) return 0;
        if (v > 1) return 1;
        return v;
    }

    private static byte ToByte255(double v)
    {
        v = Clamp01(v);
        return (byte)(v * 255.0 + 0.5);
    }
}

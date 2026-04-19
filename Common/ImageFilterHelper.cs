using System;
using System.Runtime.InteropServices;

public static unsafe class ImageFilterHelper
{
    #region 委托

    public delegate void GrayToGrayFilter8(byte src, out byte dst);
    public delegate void Gray16ToGray16Filter(ushort src, out ushort dst);

    public delegate void GrayToColorFilter8(byte src, out byte r, out byte g, out byte b);
    public delegate void Gray16ToColorFilter(ushort src, out byte r, out byte g, out byte b);

    public delegate void ColorToColorFilter8(byte r, byte g, byte b, out byte dr, out byte dg, out byte db);
    public delegate void Color16ToColor16Filter(ushort r, ushort g, ushort b, out ushort dr, out ushort dg, out ushort db);

    #endregion

    #region ImageDataDto -> ImageDataDto

    public static ImageDataDto ApplyFilter(
        ImageDataDto src,
        GrayToGrayFilter8 filter,
        bool outputManaged = false,
        bool copyAlpha = true)
    {
        if (src == null) throw new ArgumentNullException(nameof(src));
        if (filter == null) throw new ArgumentNullException(nameof(filter));

        ImageDataDtoHelper.Validate(src);

        if (src.ImageChannel != 1 || src.ImageDepth != 8)
            throw new NotSupportedException("This overload only supports ImageDataDto grayscale 8-bit.");

        if (src.HasUnmanagedImage)
        {
            return ApplyGray8ToGray8FromPointer(
                src,
                (byte*)src.Image.ToPointer(),
                src.HasUnmanagedAlpha ? (byte*)src.Alpha.ToPointer() : null,
                filter,
                outputManaged,
                copyAlpha);
        }

        fixed (byte* pImage = src.ImageBytes!)
        fixed (byte* pAlpha = src.AlphaBytes ?? Array.Empty<byte>())
        {
            return ApplyGray8ToGray8FromPointer(
                src,
                pImage,
                src.HasManagedAlpha ? pAlpha : null,
                filter,
                outputManaged,
                copyAlpha);
        }
    }

    public static ImageDataDto ApplyFilter(
        ImageDataDto src,
        Gray16ToGray16Filter filter,
        bool outputManaged = false,
        bool copyAlpha = true)
    {
        if (src == null) throw new ArgumentNullException(nameof(src));
        if (filter == null) throw new ArgumentNullException(nameof(filter));

        ImageDataDtoHelper.Validate(src);

        if (src.ImageChannel != 1 || src.ImageDepth != 16)
            throw new NotSupportedException("This overload only supports ImageDataDto grayscale 16-bit.");

        if (src.HasUnmanagedImage)
        {
            return ApplyGray16ToGray16FromPointer(
                src,
                (ushort*)src.Image.ToPointer(),
                src.HasUnmanagedAlpha ? (byte*)src.Alpha.ToPointer() : null,
                filter,
                outputManaged,
                copyAlpha);
        }

        fixed (byte* pImageBytes = src.ImageBytes!)
        fixed (byte* pAlpha = src.AlphaBytes ?? Array.Empty<byte>())
        {
            return ApplyGray16ToGray16FromPointer(
                src,
                (ushort*)pImageBytes,
                src.HasManagedAlpha ? pAlpha : null,
                filter,
                outputManaged,
                copyAlpha);
        }
    }

    #endregion

    #region ImageDataDto -> ImageColorDto

    public static ImageColorDto ApplyFilter(
        ImageDataDto src,
        GrayToColorFilter8 filter,
        bool outputManaged = false,
        bool copyAlpha = true)
    {
        if (src == null) throw new ArgumentNullException(nameof(src));
        if (filter == null) throw new ArgumentNullException(nameof(filter));

        ImageDataDtoHelper.Validate(src);

        if (src.ImageChannel != 1 || src.ImageDepth != 8)
            throw new NotSupportedException("This overload only supports ImageDataDto grayscale 8-bit.");

        if (src.HasUnmanagedImage)
        {
            return ApplyGray8ToColorFromPointer(
                src,
                (byte*)src.Image.ToPointer(),
                src.HasUnmanagedAlpha ? (byte*)src.Alpha.ToPointer() : null,
                filter,
                outputManaged,
                copyAlpha);
        }

        fixed (byte* pImage = src.ImageBytes!)
        fixed (byte* pAlpha = src.AlphaBytes ?? Array.Empty<byte>())
        {
            return ApplyGray8ToColorFromPointer(
                src,
                pImage,
                src.HasManagedAlpha ? pAlpha : null,
                filter,
                outputManaged,
                copyAlpha);
        }
    }

    public static ImageColorDto ApplyFilter(
        ImageDataDto src,
        Gray16ToColorFilter filter,
        bool outputManaged = false,
        bool copyAlpha = true)
    {
        if (src == null) throw new ArgumentNullException(nameof(src));
        if (filter == null) throw new ArgumentNullException(nameof(filter));

        ImageDataDtoHelper.Validate(src);

        if (src.ImageChannel != 1 || src.ImageDepth != 16)
            throw new NotSupportedException("This overload only supports ImageDataDto grayscale 16-bit.");

        if (src.HasUnmanagedImage)
        {
            return ApplyGray16ToColorFromPointer(
                src,
                (ushort*)src.Image.ToPointer(),
                src.HasUnmanagedAlpha ? (byte*)src.Alpha.ToPointer() : null,
                filter,
                outputManaged,
                copyAlpha);
        }

        fixed (byte* pImageBytes = src.ImageBytes!)
        fixed (byte* pAlpha = src.AlphaBytes ?? Array.Empty<byte>())
        {
            return ApplyGray16ToColorFromPointer(
                src,
                (ushort*)pImageBytes,
                src.HasManagedAlpha ? pAlpha : null,
                filter,
                outputManaged,
                copyAlpha);
        }
    }

    #endregion

    #region ImageColorDto -> ImageColorDto

    public static ImageColorDto ApplyFilter(
        ImageColorDto src,
        ColorToColorFilter8 filter,
        bool outputManaged = false,
        bool copyAlpha = true)
    {
        if (src == null) throw new ArgumentNullException(nameof(src));
        if (filter == null) throw new ArgumentNullException(nameof(filter));

        src.ValidateBasic();

        if (src.ColorSpace != ImageColorSpace.RGB ||
            src.StorageLayout != ImageStorageLayout.Interleaved ||
            src.ImageDepth != 8 ||
            src.ImageChannel != 3 ||
            src.RgbOrder != ImageRgbOrder.RGB)
        {
            throw new NotSupportedException("This overload only supports ImageColorDto RGB interleaved 8-bit, 3-channel.");
        }

        if (src.HasUnmanagedImage)
        {
            return ApplyColor8ToColor8FromPointer(
                src,
                (byte*)src.Image.ToPointer(),
                src.HasUnmanagedAlpha ? (byte*)src.Alpha.ToPointer() : null,
                filter,
                outputManaged,
                copyAlpha);
        }

        fixed (byte* pImage = src.ImageBytes!)
        fixed (byte* pAlpha = src.AlphaBytes ?? Array.Empty<byte>())
        {
            return ApplyColor8ToColor8FromPointer(
                src,
                pImage,
                src.HasManagedAlpha ? pAlpha : null,
                filter,
                outputManaged,
                copyAlpha);
        }
    }

    public static ImageColorDto ApplyFilter(
        ImageColorDto src,
        Color16ToColor16Filter filter,
        bool outputManaged = false,
        bool copyAlpha = true)
    {
        if (src == null) throw new ArgumentNullException(nameof(src));
        if (filter == null) throw new ArgumentNullException(nameof(filter));

        src.ValidateBasic();

        if (src.ColorSpace != ImageColorSpace.RGB ||
            src.StorageLayout != ImageStorageLayout.Interleaved ||
            src.ImageDepth != 16 ||
            src.ImageChannel != 3 ||
            src.RgbOrder != ImageRgbOrder.RGB)
        {
            throw new NotSupportedException("This overload only supports ImageColorDto RGB interleaved 16-bit, 3-channel.");
        }

        if (src.HasUnmanagedImage)
        {
            return ApplyColor16ToColor16FromPointer(
                src,
                (ushort*)src.Image.ToPointer(),
                src.HasUnmanagedAlpha ? (byte*)src.Alpha.ToPointer() : null,
                filter,
                outputManaged,
                copyAlpha);
        }

        fixed (byte* pImageBytes = src.ImageBytes!)
        fixed (byte* pAlpha = src.AlphaBytes ?? Array.Empty<byte>())
        {
            return ApplyColor16ToColor16FromPointer(
                src,
                (ushort*)pImageBytes,
                src.HasManagedAlpha ? pAlpha : null,
                filter,
                outputManaged,
                copyAlpha);
        }
    }

    #endregion

    #region Core: Gray8 -> Gray8

    private static ImageDataDto ApplyGray8ToGray8FromPointer(
        ImageDataDto src,
        byte* srcImage,
        byte* srcAlpha,
        GrayToGrayFilter8 filter,
        bool outputManaged,
        bool copyAlpha)
    {
        int width = src.ImageWidth;
        int height = src.ImageHeight;
        int srcStride = ImageDataDtoHelper.GetStrideBytesPerRow(src);
        int srcAlphaStride = ImageDataDtoHelper.GetAlphaStrideBytesPerRow(src);

        int dstStride = width;
        int dstImageBytes = checked(dstStride * height);
        int dstAlphaBytes = (copyAlpha && src.HasAnyAlpha) ? checked(width * height) : 0;

        IntPtr dstImage = IntPtr.Zero;
        IntPtr dstAlpha = IntPtr.Zero;
        byte[]? dstImageManaged = null;
        byte[]? dstAlphaManaged = null;

        try
        {
            if (outputManaged)
            {
                dstImageManaged = new byte[dstImageBytes];
                if (dstAlphaBytes > 0) dstAlphaManaged = new byte[dstAlphaBytes];

                fixed (byte* pDstImage = dstImageManaged)
                fixed (byte* pDstAlpha = dstAlphaManaged ?? Array.Empty<byte>())
                {
                    for (int y = 0; y < height; y++)
                    {
                        byte* sRow = srcImage + y * srcStride;
                        byte* dRow = pDstImage + y * dstStride;

                        for (int x = 0; x < width; x++)
                        {
                            filter(sRow[x], out dRow[x]);
                        }
                    }

                    if (dstAlphaManaged != null)
                    {
                        CopyAlphaPlane(srcAlpha!, width, height, srcAlphaStride, pDstAlpha, width);
                    }
                }
            }
            else
            {
                dstImage = (IntPtr)NativeMemory.Alloc((nuint)dstImageBytes);
                if (dstAlphaBytes > 0) dstAlpha = (IntPtr)NativeMemory.Alloc((nuint)dstAlphaBytes);

                byte* pDstImage = (byte*)dstImage.ToPointer();

                for (int y = 0; y < height; y++)
                {
                    byte* sRow = srcImage + y * srcStride;
                    byte* dRow = pDstImage + y * dstStride;

                    for (int x = 0; x < width; x++)
                    {
                        filter(sRow[x], out dRow[x]);
                    }
                }

                if (dstAlpha != IntPtr.Zero)
                {
                    CopyAlphaPlane(srcAlpha!, width, height, srcAlphaStride, (byte*)dstAlpha.ToPointer(), width);
                }
            }

            return new ImageDataDto
            {
                ImageWidth = width,
                ImageHeight = height,
                ImageDepth = 8,
                RealDepth = 8,
                Image = dstImage,
                ImageBytes = dstImageManaged,
                Alpha = dstAlpha,
                AlphaBytes = dstAlphaManaged,
                ImageChannel = 1,
                StrideBytesPerRow = dstStride,
                ImageMemoryMode = outputManaged ? ImageMemoryMode.Managed : ImageMemoryMode.Owned,
                AlphaMemoryMode = dstAlphaBytes > 0
                    ? (outputManaged ? ImageMemoryMode.Managed : ImageMemoryMode.Owned)
                    : ImageMemoryMode.None
            };
        }
        catch
        {
            if (dstImage != IntPtr.Zero) NativeMemory.Free(dstImage.ToPointer());
            if (dstAlpha != IntPtr.Zero) NativeMemory.Free(dstAlpha.ToPointer());
            throw;
        }
    }

    #endregion

    #region Core: Gray16 -> Gray16

    private static ImageDataDto ApplyGray16ToGray16FromPointer(
        ImageDataDto src,
        ushort* srcImage,
        byte* srcAlpha,
        Gray16ToGray16Filter filter,
        bool outputManaged,
        bool copyAlpha)
    {
        int width = src.ImageWidth;
        int height = src.ImageHeight;
        int srcStrideU16 = ImageDataDtoHelper.GetStrideBytesPerRow(src) / 2;
        int srcAlphaStride = ImageDataDtoHelper.GetAlphaStrideBytesPerRow(src);

        int dstStride = width * 2;
        int dstImageBytes = checked(dstStride * height);
        int dstAlphaBytes = (copyAlpha && src.HasAnyAlpha) ? checked(width * height) : 0;

        IntPtr dstImage = IntPtr.Zero;
        IntPtr dstAlpha = IntPtr.Zero;
        byte[]? dstImageManaged = null;
        byte[]? dstAlphaManaged = null;

        try
        {
            if (outputManaged)
            {
                dstImageManaged = new byte[dstImageBytes];
                if (dstAlphaBytes > 0) dstAlphaManaged = new byte[dstAlphaBytes];

                fixed (byte* pDstImageBytes = dstImageManaged)
                fixed (byte* pDstAlpha = dstAlphaManaged ?? Array.Empty<byte>())
                {
                    ushort* pDstImage = (ushort*)pDstImageBytes;

                    for (int y = 0; y < height; y++)
                    {
                        ushort* sRow = srcImage + y * srcStrideU16;
                        ushort* dRow = pDstImage + y * width;

                        for (int x = 0; x < width; x++)
                        {
                            filter(sRow[x], out dRow[x]);
                        }
                    }

                    if (dstAlphaManaged != null)
                    {
                        CopyAlphaPlane(srcAlpha!, width, height, srcAlphaStride, pDstAlpha, width);
                    }
                }
            }
            else
            {
                dstImage = (IntPtr)NativeMemory.Alloc((nuint)dstImageBytes);
                if (dstAlphaBytes > 0) dstAlpha = (IntPtr)NativeMemory.Alloc((nuint)dstAlphaBytes);

                ushort* pDstImage = (ushort*)dstImage.ToPointer();

                for (int y = 0; y < height; y++)
                {
                    ushort* sRow = srcImage + y * srcStrideU16;
                    ushort* dRow = pDstImage + y * width;

                    for (int x = 0; x < width; x++)
                    {
                        filter(sRow[x], out dRow[x]);
                    }
                }

                if (dstAlpha != IntPtr.Zero)
                {
                    CopyAlphaPlane(srcAlpha!, width, height, srcAlphaStride, (byte*)dstAlpha.ToPointer(), width);
                }
            }

            return new ImageDataDto
            {
                ImageWidth = width,
                ImageHeight = height,
                ImageDepth = 16,
                RealDepth = src.RealDepth,
                Image = dstImage,
                ImageBytes = dstImageManaged,
                Alpha = dstAlpha,
                AlphaBytes = dstAlphaManaged,
                ImageChannel = 1,
                StrideBytesPerRow = dstStride,
                ImageMemoryMode = outputManaged ? ImageMemoryMode.Managed : ImageMemoryMode.Owned,
                AlphaMemoryMode = dstAlphaBytes > 0
                    ? (outputManaged ? ImageMemoryMode.Managed : ImageMemoryMode.Owned)
                    : ImageMemoryMode.None
            };
        }
        catch
        {
            if (dstImage != IntPtr.Zero) NativeMemory.Free(dstImage.ToPointer());
            if (dstAlpha != IntPtr.Zero) NativeMemory.Free(dstAlpha.ToPointer());
            throw;
        }
    }

    #endregion

    #region Core: Gray8 -> Color

    private static ImageColorDto ApplyGray8ToColorFromPointer(
        ImageDataDto src,
        byte* srcImage,
        byte* srcAlpha,
        GrayToColorFilter8 filter,
        bool outputManaged,
        bool copyAlpha)
    {
        int width = src.ImageWidth;
        int height = src.ImageHeight;
        int srcStride = ImageDataDtoHelper.GetStrideBytesPerRow(src);
        int srcAlphaStride = ImageDataDtoHelper.GetAlphaStrideBytesPerRow(src);

        int dstStride = width * 3;
        int dstImageBytes = checked(dstStride * height);
        int dstAlphaBytes = (copyAlpha && src.HasAnyAlpha) ? checked(width * height) : 0;

        IntPtr dstImage = IntPtr.Zero;
        IntPtr dstAlpha = IntPtr.Zero;
        byte[]? dstImageManaged = null;
        byte[]? dstAlphaManaged = null;

        try
        {
            if (outputManaged)
            {
                dstImageManaged = new byte[dstImageBytes];
                if (dstAlphaBytes > 0) dstAlphaManaged = new byte[dstAlphaBytes];

                fixed (byte* pDstImage = dstImageManaged)
                fixed (byte* pDstAlpha = dstAlphaManaged ?? Array.Empty<byte>())
                {
                    for (int y = 0; y < height; y++)
                    {
                        byte* sRow = srcImage + y * srcStride;
                        byte* dRow = pDstImage + y * dstStride;

                        for (int x = 0; x < width; x++)
                        {
                            filter(sRow[x], out byte r, out byte g, out byte b);

                            int di = x * 3;
                            dRow[di] = r;
                            dRow[di + 1] = g;
                            dRow[di + 2] = b;
                        }
                    }

                    if (dstAlphaManaged != null)
                    {
                        CopyAlphaPlane(srcAlpha!, width, height, srcAlphaStride, pDstAlpha, width);
                    }
                }
            }
            else
            {
                dstImage = (IntPtr)NativeMemory.Alloc((nuint)dstImageBytes);
                if (dstAlphaBytes > 0) dstAlpha = (IntPtr)NativeMemory.Alloc((nuint)dstAlphaBytes);

                byte* pDstImage = (byte*)dstImage.ToPointer();

                for (int y = 0; y < height; y++)
                {
                    byte* sRow = srcImage + y * srcStride;
                    byte* dRow = pDstImage + y * dstStride;

                    for (int x = 0; x < width; x++)
                    {
                        filter(sRow[x], out byte r, out byte g, out byte b);

                        int di = x * 3;
                        dRow[di] = r;
                        dRow[di + 1] = g;
                        dRow[di + 2] = b;
                    }
                }

                if (dstAlpha != IntPtr.Zero)
                {
                    CopyAlphaPlane(srcAlpha!, width, height, srcAlphaStride, (byte*)dstAlpha.ToPointer(), width);
                }
            }

            return NewColorDto(width, height, 8, 8, dstImage, dstImageManaged, dstAlpha, dstAlphaManaged, dstStride, dstAlphaBytes, outputManaged);
        }
        catch
        {
            if (dstImage != IntPtr.Zero) NativeMemory.Free(dstImage.ToPointer());
            if (dstAlpha != IntPtr.Zero) NativeMemory.Free(dstAlpha.ToPointer());
            throw;
        }
    }

    #endregion

    #region Core: Gray16 -> Color

    private static ImageColorDto ApplyGray16ToColorFromPointer(
        ImageDataDto src,
        ushort* srcImage,
        byte* srcAlpha,
        Gray16ToColorFilter filter,
        bool outputManaged,
        bool copyAlpha)
    {
        int width = src.ImageWidth;
        int height = src.ImageHeight;
        int srcStrideU16 = ImageDataDtoHelper.GetStrideBytesPerRow(src) / 2;
        int srcAlphaStride = ImageDataDtoHelper.GetAlphaStrideBytesPerRow(src);

        int dstStride = width * 3;
        int dstImageBytes = checked(dstStride * height);
        int dstAlphaBytes = (copyAlpha && src.HasAnyAlpha) ? checked(width * height) : 0;

        IntPtr dstImage = IntPtr.Zero;
        IntPtr dstAlpha = IntPtr.Zero;
        byte[]? dstImageManaged = null;
        byte[]? dstAlphaManaged = null;

        try
        {
            if (outputManaged)
            {
                dstImageManaged = new byte[dstImageBytes];
                if (dstAlphaBytes > 0) dstAlphaManaged = new byte[dstAlphaBytes];

                fixed (byte* pDstImage = dstImageManaged)
                fixed (byte* pDstAlpha = dstAlphaManaged ?? Array.Empty<byte>())
                {
                    for (int y = 0; y < height; y++)
                    {
                        ushort* sRow = srcImage + y * srcStrideU16;
                        byte* dRow = pDstImage + y * dstStride;

                        for (int x = 0; x < width; x++)
                        {
                            filter(sRow[x], out byte r, out byte g, out byte b);

                            int di = x * 3;
                            dRow[di] = r;
                            dRow[di + 1] = g;
                            dRow[di + 2] = b;
                        }
                    }

                    if (dstAlphaManaged != null)
                    {
                        CopyAlphaPlane(srcAlpha!, width, height, srcAlphaStride, pDstAlpha, width);
                    }
                }
            }
            else
            {
                dstImage = (IntPtr)NativeMemory.Alloc((nuint)dstImageBytes);
                if (dstAlphaBytes > 0) dstAlpha = (IntPtr)NativeMemory.Alloc((nuint)dstAlphaBytes);

                byte* pDstImage = (byte*)dstImage.ToPointer();

                for (int y = 0; y < height; y++)
                {
                    ushort* sRow = srcImage + y * srcStrideU16;
                    byte* dRow = pDstImage + y * dstStride;

                    for (int x = 0; x < width; x++)
                    {
                        filter(sRow[x], out byte r, out byte g, out byte b);

                        int di = x * 3;
                        dRow[di] = r;
                        dRow[di + 1] = g;
                        dRow[di + 2] = b;
                    }
                }

                if (dstAlpha != IntPtr.Zero)
                {
                    CopyAlphaPlane(srcAlpha!, width, height, srcAlphaStride, (byte*)dstAlpha.ToPointer(), width);
                }
            }

            return NewColorDto(width, height, 8, 8, dstImage, dstImageManaged, dstAlpha, dstAlphaManaged, dstStride, dstAlphaBytes, outputManaged);
        }
        catch
        {
            if (dstImage != IntPtr.Zero) NativeMemory.Free(dstImage.ToPointer());
            if (dstAlpha != IntPtr.Zero) NativeMemory.Free(dstAlpha.ToPointer());
            throw;
        }
    }

    #endregion

    #region Core: Color8 -> Color8

    private static ImageColorDto ApplyColor8ToColor8FromPointer(
        ImageColorDto src,
        byte* srcImage,
        byte* srcAlpha,
        ColorToColorFilter8 filter,
        bool outputManaged,
        bool copyAlpha)
    {
        int width = src.ImageWidth;
        int height = src.ImageHeight;
        int srcStride = src.GetStrideBytesPerRow();
        int srcAlphaStride = src.GetAlphaStrideBytesPerRow();

        int dstStride = width * 3;
        int dstImageBytes = checked(dstStride * height);
        int dstAlphaBytes = (copyAlpha && src.HasAnyAlpha) ? checked(width * height) : 0;

        IntPtr dstImage = IntPtr.Zero;
        IntPtr dstAlpha = IntPtr.Zero;
        byte[]? dstImageManaged = null;
        byte[]? dstAlphaManaged = null;

        try
        {
            if (outputManaged)
            {
                dstImageManaged = new byte[dstImageBytes];
                if (dstAlphaBytes > 0) dstAlphaManaged = new byte[dstAlphaBytes];

                fixed (byte* pDstImage = dstImageManaged)
                fixed (byte* pDstAlpha = dstAlphaManaged ?? Array.Empty<byte>())
                {
                    for (int y = 0; y < height; y++)
                    {
                        byte* sRow = srcImage + y * srcStride;
                        byte* dRow = pDstImage + y * dstStride;

                        for (int x = 0; x < width; x++)
                        {
                            int si = x * 3;
                            int di = x * 3;

                            filter(
                                sRow[si],
                                sRow[si + 1],
                                sRow[si + 2],
                                out dRow[di],
                                out dRow[di + 1],
                                out dRow[di + 2]);
                        }
                    }

                    if (dstAlphaManaged != null)
                    {
                        CopyAlphaPlane(srcAlpha!, width, height, srcAlphaStride, pDstAlpha, width);
                    }
                }
            }
            else
            {
                dstImage = (IntPtr)NativeMemory.Alloc((nuint)dstImageBytes);
                if (dstAlphaBytes > 0) dstAlpha = (IntPtr)NativeMemory.Alloc((nuint)dstAlphaBytes);

                byte* pDstImage = (byte*)dstImage.ToPointer();

                for (int y = 0; y < height; y++)
                {
                    byte* sRow = srcImage + y * srcStride;
                    byte* dRow = pDstImage + y * dstStride;

                    for (int x = 0; x < width; x++)
                    {
                        int si = x * 3;
                        int di = x * 3;

                        filter(
                            sRow[si],
                            sRow[si + 1],
                            sRow[si + 2],
                            out dRow[di],
                            out dRow[di + 1],
                            out dRow[di + 2]);
                    }
                }

                if (dstAlpha != IntPtr.Zero)
                {
                    CopyAlphaPlane(srcAlpha!, width, height, srcAlphaStride, (byte*)dstAlpha.ToPointer(), width);
                }
            }

            return NewColorDto(width, height, 8, 8, dstImage, dstImageManaged, dstAlpha, dstAlphaManaged, dstStride, dstAlphaBytes, outputManaged);
        }
        catch
        {
            if (dstImage != IntPtr.Zero) NativeMemory.Free(dstImage.ToPointer());
            if (dstAlpha != IntPtr.Zero) NativeMemory.Free(dstAlpha.ToPointer());
            throw;
        }
    }

    #endregion

    #region Core: Color16 -> Color16

    private static ImageColorDto ApplyColor16ToColor16FromPointer(
        ImageColorDto src,
        ushort* srcImage,
        byte* srcAlpha,
        Color16ToColor16Filter filter,
        bool outputManaged,
        bool copyAlpha)
    {
        int width = src.ImageWidth;
        int height = src.ImageHeight;
        int srcStrideU16 = src.GetStrideBytesPerRow() / 2;
        int srcAlphaStride = src.GetAlphaStrideBytesPerRow();

        int dstStride = width * 3 * 2;
        int dstImageBytes = checked(dstStride * height);
        int dstAlphaBytes = (copyAlpha && src.HasAnyAlpha) ? checked(width * height) : 0;

        IntPtr dstImage = IntPtr.Zero;
        IntPtr dstAlpha = IntPtr.Zero;
        byte[]? dstImageManaged = null;
        byte[]? dstAlphaManaged = null;

        try
        {
            if (outputManaged)
            {
                dstImageManaged = new byte[dstImageBytes];
                if (dstAlphaBytes > 0) dstAlphaManaged = new byte[dstAlphaBytes];

                fixed (byte* pDstImageBytes = dstImageManaged)
                fixed (byte* pDstAlpha = dstAlphaManaged ?? Array.Empty<byte>())
                {
                    ushort* pDstImage = (ushort*)pDstImageBytes;

                    for (int y = 0; y < height; y++)
                    {
                        ushort* sRow = srcImage + y * srcStrideU16;
                        ushort* dRow = pDstImage + y * width * 3;

                        for (int x = 0; x < width; x++)
                        {
                            int si = x * 3;
                            int di = x * 3;

                            filter(
                                sRow[si],
                                sRow[si + 1],
                                sRow[si + 2],
                                out dRow[di],
                                out dRow[di + 1],
                                out dRow[di + 2]);
                        }
                    }

                    if (dstAlphaManaged != null)
                    {
                        CopyAlphaPlane(srcAlpha!, width, height, srcAlphaStride, pDstAlpha, width);
                    }
                }
            }
            else
            {
                dstImage = (IntPtr)NativeMemory.Alloc((nuint)dstImageBytes);
                if (dstAlphaBytes > 0) dstAlpha = (IntPtr)NativeMemory.Alloc((nuint)dstAlphaBytes);

                ushort* pDstImage = (ushort*)dstImage.ToPointer();

                for (int y = 0; y < height; y++)
                {
                    ushort* sRow = srcImage + y * srcStrideU16;
                    ushort* dRow = pDstImage + y * width * 3;

                    for (int x = 0; x < width; x++)
                    {
                        int si = x * 3;
                        int di = x * 3;

                        filter(
                            sRow[si],
                            sRow[si + 1],
                            sRow[si + 2],
                            out dRow[di],
                            out dRow[di + 1],
                            out dRow[di + 2]);
                    }
                }

                if (dstAlpha != IntPtr.Zero)
                {
                    CopyAlphaPlane(srcAlpha!, width, height, srcAlphaStride, (byte*)dstAlpha.ToPointer(), width);
                }
            }

            return new ImageColorDto
            {
                ImageWidth = width,
                ImageHeight = height,
                ImageDepth = 16,
                RealDepth = src.RealDepth,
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
            if (dstImage != IntPtr.Zero) NativeMemory.Free(dstImage.ToPointer());
            if (dstAlpha != IntPtr.Zero) NativeMemory.Free(dstAlpha.ToPointer());
            throw;
        }
    }

    #endregion

    #region Helpers

    private static ImageColorDto NewColorDto(
        int width,
        int height,
        int depth,
        int realDepth,
        IntPtr image,
        byte[]? imageBytes,
        IntPtr alpha,
        byte[]? alphaBytes,
        int stride,
        int alphaBytesCount,
        bool outputManaged)
    {
        return new ImageColorDto
        {
            ImageWidth = width,
            ImageHeight = height,
            ImageDepth = depth,
            RealDepth = realDepth,
            Image = image,
            ImageBytes = imageBytes,
            Alpha = alpha,
            AlphaBytes = alphaBytes,
            ImageChannel = 3,
            StrideBytesPerRow = stride,
            ImageMemoryMode = outputManaged ? ImageMemoryMode.Managed : ImageMemoryMode.Owned,
            AlphaMemoryMode = alphaBytesCount > 0
                ? (outputManaged ? ImageMemoryMode.Managed : ImageMemoryMode.Owned)
                : ImageMemoryMode.None,
            ColorSpace = ImageColorSpace.RGB,
            StorageLayout = ImageStorageLayout.Interleaved,
            RgbOrder = ImageRgbOrder.RGB,
            AlphaMode = alphaBytesCount > 0 ? ImageAlphaMode.SeparatePlane8Bit : ImageAlphaMode.None
        };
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
            byte* sRow = srcAlpha + y * srcAlphaStride;
            byte* dRow = dstAlpha + y * dstAlphaStride;

            for (int x = 0; x < width; x++)
            {
                dRow[x] = sRow[x];
            }
        }
    }

    #endregion
}
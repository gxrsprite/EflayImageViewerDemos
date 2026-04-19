using System;
using System.Runtime.InteropServices;

public static unsafe class ImageColorDtoTransform
{
    #region Public API - Rotate / Flip

    /// <summary>
    /// 顺时针旋转 90 度
    /// </summary>
    public static ImageColorDto Rotate90(ImageColorDto src, bool outputManaged = false)
    {
        return RotateAndFlip(src, 90, flipX: false, flipY: false, outputManaged: outputManaged);
    }

    /// <summary>
    /// 旋转 180 度
    /// </summary>
    public static ImageColorDto Rotate180(ImageColorDto src, bool outputManaged = false)
    {
        return RotateAndFlip(src, 180, flipX: false, flipY: false, outputManaged: outputManaged);
    }

    /// <summary>
    /// 顺时针旋转 270 度
    /// </summary>
    public static ImageColorDto Rotate270(ImageColorDto src, bool outputManaged = false)
    {
        return RotateAndFlip(src, 270, flipX: false, flipY: false, outputManaged: outputManaged);
    }

    /// <summary>
    /// 水平翻转
    /// </summary>
    public static ImageColorDto FlipHorizontal(ImageColorDto src, bool outputManaged = false)
    {
        return RotateAndFlip(src, 0, flipX: true, flipY: false, outputManaged: outputManaged);
    }

    /// <summary>
    /// 垂直翻转
    /// </summary>
    public static ImageColorDto FlipVertical(ImageColorDto src, bool outputManaged = false)
    {
        return RotateAndFlip(src, 0, flipX: false, flipY: true, outputManaged: outputManaged);
    }

    /// <summary>
    /// 统一的旋转+翻转入口。
    /// rotation 仅支持 0 / 90 / 180 / 270
    /// flipX 表示对结果做水平翻转
    /// flipY 表示对结果做垂直翻转
    /// </summary>
    public static ImageColorDto RotateAndFlip(
        ImageColorDto src,
        int rotation,
        bool flipX,
        bool flipY,
        bool outputManaged = false)
    {
        ValidateTransformable(src);

        rotation = NormalizeAngle(rotation);

        // 没有任何变化时，直接拷贝一份
        if (rotation == 0 && !flipX && !flipY)
        {
            return Clone(src, outputManaged, cloneAlpha: true);
        }

        if (src.HasUnmanagedImage)
        {
            return RotateAndFlipFromPointer(
                src,
                src.Image.ToPointer(),
                src.HasUnmanagedAlpha ? src.Alpha.ToPointer() : null,
                rotation,
                flipX,
                flipY,
                outputManaged);
        }

        fixed (byte* pImage = src.ImageBytes!)
        fixed (byte* pAlpha = src.AlphaBytes ?? Array.Empty<byte>())
        {
            return RotateAndFlipFromPointer(
                src,
                pImage,
                src.HasManagedAlpha ? pAlpha : null,
                rotation,
                flipX,
                flipY,
                outputManaged);
        }
    }

    #endregion

    #region Core - Entry Dispatcher

    /// <summary>
    /// 从指针入口执行旋转翻转。
    /// srcImagePtr 指向主图像数据。
    /// srcAlphaPtr 指向独立 Alpha 平面，允许为空。
    /// </summary>
    private static ImageColorDto RotateAndFlipFromPointer(
        ImageColorDto src,
        void* srcImagePtr,
        void* srcAlphaPtr,
        int rotation,
        bool flipX,
        bool flipY,
        bool outputManaged)
    {
        int srcStride = src.GetStrideBytesPerRow();
        int srcAlphaStride = src.GetAlphaStrideBytesPerRow();

        int bytesPerPixel = checked(src.ImageChannel * (src.ImageDepth / 8));

        int dstWidth = (rotation == 90 || rotation == 270) ? src.ImageHeight : src.ImageWidth;
        int dstHeight = (rotation == 90 || rotation == 270) ? src.ImageWidth : src.ImageHeight;
        int dstStride = checked(dstWidth * bytesPerPixel);

        int dstImageBytes = checked(dstStride * dstHeight);
        int dstAlphaBytes = src.HasAnyAlpha ? checked(dstWidth * dstHeight) : 0;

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
                    RotateAndFlipCore(
                        (byte*)srcImagePtr,
                        src.ImageWidth,
                        src.ImageHeight,
                        srcStride,
                        bytesPerPixel,
                        (byte*)srcAlphaPtr,
                        srcAlphaStride,
                        pDstImage,
                        dstWidth,
                        dstHeight,
                        dstStride,
                        dstAlphaManaged != null ? pDstAlpha : null,
                        dstWidth,
                        rotation,
                        flipX,
                        flipY);
                }
            }
            else
            {
                dstImage = (IntPtr)NativeMemory.Alloc((nuint)dstImageBytes);

                if (dstAlphaBytes > 0)
                    dstAlpha = (IntPtr)NativeMemory.Alloc((nuint)dstAlphaBytes);

                RotateAndFlipCore(
                    (byte*)srcImagePtr,
                    src.ImageWidth,
                    src.ImageHeight,
                    srcStride,
                    bytesPerPixel,
                    (byte*)srcAlphaPtr,
                    srcAlphaStride,
                    (byte*)dstImage,
                    dstWidth,
                    dstHeight,
                    dstStride,
                    dstAlpha != IntPtr.Zero ? (byte*)dstAlpha : null,
                    dstWidth,
                    rotation,
                    flipX,
                    flipY);
            }

            return NewColorDto(
                src,
                dstWidth,
                dstHeight,
                dstImage,
                dstImageManaged,
                dstAlpha,
                dstAlphaManaged,
                dstStride,
                dstAlphaBytes,
                outputManaged);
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

    #endregion

    #region Core - Pixel Transform

    /// <summary>
    /// 核心像素搬运逻辑。
    /// 对每个源像素先做旋转，再对旋转后的目标坐标应用 flipX / flipY。
    /// 支持独立 Alpha 平面同步变换。
    /// </summary>
    private static void RotateAndFlipCore(
        byte* srcImage,
        int srcWidth,
        int srcHeight,
        int srcStride,
        int bytesPerPixel,
        byte* srcAlpha,
        int srcAlphaStride,
        byte* dstImage,
        int dstWidth,
        int dstHeight,
        int dstStride,
        byte* dstAlpha,
        int dstAlphaStride,
        int rotation,
        bool flipX,
        bool flipY)
    {
        for (int sy = 0; sy < srcHeight; sy++)
        {
            byte* srcRow = srcImage + sy * srcStride;
            byte* srcAlphaRow = srcAlpha != null ? srcAlpha + sy * srcAlphaStride : null;

            for (int sx = 0; sx < srcWidth; sx++)
            {
                int dx, dy;

                switch (rotation)
                {
                    case 0:
                        dx = sx;
                        dy = sy;
                        break;

                    case 90:
                        dx = srcHeight - 1 - sy;
                        dy = sx;
                        break;

                    case 180:
                        dx = srcWidth - 1 - sx;
                        dy = srcHeight - 1 - sy;
                        break;

                    case 270:
                        dx = sy;
                        dy = srcWidth - 1 - sx;
                        break;

                    default:
                        throw new ArgumentOutOfRangeException(nameof(rotation));
                }

                if (flipX)
                    dx = dstWidth - 1 - dx;

                if (flipY)
                    dy = dstHeight - 1 - dy;

                byte* srcPixel = srcRow + sx * bytesPerPixel;
                byte* dstPixel = dstImage + dy * dstStride + dx * bytesPerPixel;

                for (int i = 0; i < bytesPerPixel; i++)
                {
                    dstPixel[i] = srcPixel[i];
                }

                if (srcAlphaRow != null && dstAlpha != null)
                {
                    dstAlpha[dy * dstAlphaStride + dx] = srcAlphaRow[sx];
                }
            }
        }
    }

    #endregion

    #region Public API - Clone

    /// <summary>
    /// 深拷贝 ImageColorDto。
    /// 会根据 MemoryConvertType 决定输出托管版本还是非托管版本。
    /// </summary>
    public static ImageColorDto Clone(
        ImageColorDto src,
        MemoryConvertType convertType = MemoryConvertType.AsSame,
        bool cloneAlpha = true)
    {
        ValidateTransformable(src);

        bool outputManaged = convertType switch
        {
            MemoryConvertType.AsSame => src.ImageMemoryMode == ImageMemoryMode.Managed,
            MemoryConvertType.ToManaged => true,
            MemoryConvertType.ToUnmanaged => false,
            _ => throw new ArgumentOutOfRangeException(nameof(convertType))
        };

        return Clone(src, outputManaged, cloneAlpha);
    }

    /// <summary>
    /// 兼容旧接口：按布尔选择输出托管/非托管。
    /// </summary>
    public static ImageColorDto Clone(
        ImageColorDto src,
        bool outputManaged = false,
        bool cloneAlpha = true)
    {
        return CloneInternal(src, outputManaged, cloneAlpha);
    }

    private static ImageColorDto CloneInternal(
        ImageColorDto src,
        bool outputManaged,
        bool cloneAlpha)
    {
        ValidateTransformable(src);

        if (src.HasUnmanagedImage)
        {
            return CloneFromPointer(
                src,
                src.Image.ToPointer(),
                src.HasUnmanagedAlpha ? src.Alpha.ToPointer() : null,
                outputManaged,
                cloneAlpha);
        }

        fixed (byte* pImage = src.ImageBytes!)
        fixed (byte* pAlpha = src.AlphaBytes ?? Array.Empty<byte>())
        {
            return CloneFromPointer(
                src,
                pImage,
                src.HasManagedAlpha ? pAlpha : null,
                outputManaged,
                cloneAlpha);
        }
    }

    private static ImageColorDto CloneFromPointer(
        ImageColorDto src,
        void* srcImagePtr,
        void* srcAlphaPtr,
        bool outputManaged,
        bool cloneAlpha)
    {
        int width = src.ImageWidth;
        int height = src.ImageHeight;
        int stride = src.GetStrideBytesPerRow();
        int imageBytes = checked(stride * height);

        int alphaStride = src.GetAlphaStrideBytesPerRow();
        int alphaBytes = (cloneAlpha && src.HasAnyAlpha) ? checked(alphaStride * height) : 0;

        IntPtr dstImage = IntPtr.Zero;
        IntPtr dstAlpha = IntPtr.Zero;
        byte[]? dstImageManaged = null;
        byte[]? dstAlphaManaged = null;

        try
        {
            if (outputManaged)
            {
                dstImageManaged = new byte[imageBytes];
                if (alphaBytes > 0)
                    dstAlphaManaged = new byte[alphaBytes];

                fixed (byte* pDstImage = dstImageManaged)
                fixed (byte* pDstAlpha = dstAlphaManaged ?? Array.Empty<byte>())
                {
                    Buffer.MemoryCopy(srcImagePtr, pDstImage, imageBytes, imageBytes);

                    if (alphaBytes > 0 && srcAlphaPtr != null)
                    {
                        Buffer.MemoryCopy(srcAlphaPtr, pDstAlpha, alphaBytes, alphaBytes);
                    }
                }
            }
            else
            {
                dstImage = (IntPtr)NativeMemory.Alloc((nuint)imageBytes);
                Buffer.MemoryCopy(srcImagePtr, dstImage.ToPointer(), imageBytes, imageBytes);

                if (alphaBytes > 0 && srcAlphaPtr != null)
                {
                    dstAlpha = (IntPtr)NativeMemory.Alloc((nuint)alphaBytes);
                    Buffer.MemoryCopy(srcAlphaPtr, dstAlpha.ToPointer(), alphaBytes, alphaBytes);
                }
            }

            return NewColorDto(
                src,
                width,
                height,
                dstImage,
                dstImageManaged,
                dstAlpha,
                dstAlphaManaged,
                stride,
                alphaBytes,
                outputManaged);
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

    #endregion

    #region Public API - Convenience Wrappers

    /// <summary>
    /// 仅旋转，不翻转。
    /// </summary>
    public static ImageColorDto Rotate(ImageColorDto src, int rotation, bool outputManaged = false)
    {
        return RotateAndFlip(src, rotation, flipX: false, flipY: false, outputManaged: outputManaged);
    }

    #endregion

    #region Validation

    /// <summary>
    /// 检查当前 ImageColorDto 是否满足本类支持的变换前提。
    /// 当前仅支持：
    /// RGB / Interleaved / RGB顺序 / 3通道 / 8或16位 / 独立Alpha或无Alpha
    /// </summary>
    private static void ValidateTransformable(ImageColorDto src)
    {
        if (src == null)
            throw new ArgumentNullException(nameof(src));

        src.ValidateBasic();

        if (src.ColorSpace != ImageColorSpace.RGB)
            throw new NotSupportedException("Only RGB color space is supported.");

        if (src.StorageLayout != ImageStorageLayout.Interleaved)
            throw new NotSupportedException("Only interleaved RGB layout is supported.");

        if (src.RgbOrder != ImageRgbOrder.RGB && src.RgbOrder != ImageRgbOrder.BGR)
            throw new NotSupportedException("Only RGB/BGR order is supported in this version.");

        if (src.ImageChannel != 3)
            throw new NotSupportedException("Only 3-channel RGB is supported in this version.");

        if (src.ImageDepth != 8 && src.ImageDepth != 16)
            throw new NotSupportedException("Only 8/16-bit RGB is supported.");

        if (src.AlphaMode != ImageAlphaMode.None &&
            src.AlphaMode != ImageAlphaMode.SeparatePlane8Bit)
        {
            throw new NotSupportedException("Only None or SeparatePlane8Bit alpha mode is supported.");
        }
    }

    #endregion

    #region DTO Creation Helpers

    /// <summary>
    /// 根据源图像的元信息创建新的 ImageColorDto。
    /// 主图像缓冲区和 Alpha 缓冲区由调用方提前准备好。
    /// </summary>
    private static ImageColorDto NewColorDto(
        ImageColorDto src,
        int width,
        int height,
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
            ImageDepth = src.ImageDepth,
            RealDepth = src.RealDepth,
            Image = image,
            ImageBytes = imageBytes,
            Alpha = alpha,
            AlphaBytes = alphaBytes,
            ImageChannel = src.ImageChannel,
            StrideBytesPerRow = stride,
            ImageMemoryMode = outputManaged ? ImageMemoryMode.Managed : ImageMemoryMode.Owned,
            AlphaMemoryMode = alphaBytesCount > 0
                ? (outputManaged ? ImageMemoryMode.Managed : ImageMemoryMode.Owned)
                : ImageMemoryMode.None,
            ColorSpace = src.ColorSpace,
            StorageLayout = src.StorageLayout,
            RgbOrder = src.RgbOrder,
            AlphaMode = alphaBytesCount > 0 ? ImageAlphaMode.SeparatePlane8Bit : ImageAlphaMode.None
        };
    }

    #endregion

    #region Resize

    /// <summary>
    /// 自适应缩放。
    /// 大图大比例缩小时优先使用 Nearest，否则使用 Bicubic。
    /// </summary>
    public static ImageColorDto ResizeAdaptive(
        ImageColorDto src,
        int dstWidth,
        int dstHeight,
        bool outputManaged = false)
    {
        if (src == null) throw new ArgumentNullException(nameof(src));
        ValidateTransformable(src);

        if (dstWidth <= 0) throw new ArgumentOutOfRangeException(nameof(dstWidth));
        if (dstHeight <= 0) throw new ArgumentOutOfRangeException(nameof(dstHeight));

        double scaleX = (double)dstWidth / src.ImageWidth;
        double scaleY = (double)dstHeight / src.ImageHeight;
        double minScale = Math.Min(scaleX, scaleY);

        long srcPixels = (long)src.ImageWidth * src.ImageHeight;

        bool useNearest =
            minScale <= 0.5 ||
            (srcPixels >= 4096L * 4096L && minScale < 1.0);

        if (useNearest)
            return ResizeNearest(src, dstWidth, dstHeight, outputManaged);

        return ResizeBicubic(src, dstWidth, dstHeight, outputManaged);
    }

    /// <summary>
    /// 指定缩放模式。
    /// </summary>
    public static ImageColorDto Resize(
        ImageColorDto src,
        int dstWidth,
        int dstHeight,
        ImageResizeMode mode,
        bool outputManaged = false)
    {
        return mode switch
        {
            ImageResizeMode.Nearest => ResizeNearest(src, dstWidth, dstHeight, outputManaged),
            ImageResizeMode.Bicubic => ResizeBicubic(src, dstWidth, dstHeight, outputManaged),
            _ => ResizeAdaptive(src, dstWidth, dstHeight, outputManaged),
        };
    }

    /// <summary>
    /// 最近邻缩放。
    /// </summary>
    public static ImageColorDto ResizeNearest(
        ImageColorDto src,
        int dstWidth,
        int dstHeight,
        bool outputManaged = false)
    {
        ValidateTransformable(src);

        if (src.HasUnmanagedImage)
        {
            return ResizeNearestFromPointer(
                src,
                src.Image.ToPointer(),
                src.HasUnmanagedAlpha ? src.Alpha.ToPointer() : null,
                dstWidth,
                dstHeight,
                outputManaged);
        }

        fixed (byte* pImage = src.ImageBytes!)
        fixed (byte* pAlpha = src.AlphaBytes ?? Array.Empty<byte>())
        {
            return ResizeNearestFromPointer(
                src,
                pImage,
                src.HasManagedAlpha ? pAlpha : null,
                dstWidth,
                dstHeight,
                outputManaged);
        }
    }

    private static ImageColorDto ResizeNearestFromPointer(
        ImageColorDto src,
        void* srcImagePtr,
        void* srcAlphaPtr,
        int dstWidth,
        int dstHeight,
        bool outputManaged)
    {
        int srcStride = src.GetStrideBytesPerRow();
        int srcAlphaStride = src.GetAlphaStrideBytesPerRow();
        int bytesPerSample = src.ImageDepth / 8;
        int channels = src.ImageChannel;
        int bytesPerPixel = channels * bytesPerSample;

        int dstStride = checked(dstWidth * bytesPerPixel);
        int dstImageBytes = checked(dstStride * dstHeight);
        int dstAlphaBytes = src.HasAnyAlpha ? checked(dstWidth * dstHeight) : 0;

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
                    ResizeNearestCore(
                        srcImagePtr,
                        src.ImageWidth,
                        src.ImageHeight,
                        srcStride,
                        channels,
                        src.ImageDepth,
                        pDstImage,
                        dstWidth,
                        dstHeight,
                        dstStride);

                    if (srcAlphaPtr != null && dstAlphaManaged != null)
                    {
                        ResizeNearestPlane8(
                            (byte*)srcAlphaPtr,
                            src.ImageWidth,
                            src.ImageHeight,
                            srcAlphaStride,
                            pDstAlpha,
                            dstWidth,
                            dstHeight,
                            dstWidth);
                    }
                }
            }
            else
            {
                dstImage = (IntPtr)NativeMemory.Alloc((nuint)dstImageBytes);
                if (dstAlphaBytes > 0) dstAlpha = (IntPtr)NativeMemory.Alloc((nuint)dstAlphaBytes);

                ResizeNearestCore(
                    srcImagePtr,
                    src.ImageWidth,
                    src.ImageHeight,
                    srcStride,
                    channels,
                    src.ImageDepth,
                    dstImage.ToPointer(),
                    dstWidth,
                    dstHeight,
                    dstStride);

                if (srcAlphaPtr != null && dstAlpha != IntPtr.Zero)
                {
                    ResizeNearestPlane8(
                        (byte*)srcAlphaPtr,
                        src.ImageWidth,
                        src.ImageHeight,
                        srcAlphaStride,
                        (byte*)dstAlpha.ToPointer(),
                        dstWidth,
                        dstHeight,
                        dstWidth);
                }
            }

            return NewColorDto(
                src,
                dstWidth,
                dstHeight,
                dstImage,
                dstImageManaged,
                dstAlpha,
                dstAlphaManaged,
                dstStride,
                dstAlphaBytes,
                outputManaged);
        }
        catch
        {
            if (dstImage != IntPtr.Zero) NativeMemory.Free(dstImage.ToPointer());
            if (dstAlpha != IntPtr.Zero) NativeMemory.Free(dstAlpha.ToPointer());
            throw;
        }
    }

    /// <summary>
    /// 双三次缩放。
    /// </summary>
    public static ImageColorDto ResizeBicubic(
        ImageColorDto src,
        int dstWidth,
        int dstHeight,
        bool outputManaged = false)
    {
        ValidateTransformable(src);

        if (dstWidth <= 0 || dstHeight <= 0)
            throw new ArgumentException("目标宽高必须大于 0");

        if (src.ImageWidth == dstWidth && src.ImageHeight == dstHeight)
            return ImageColorDtoHelper.Clone(src, outputManaged ? MemoryConvertType.ToManaged : MemoryConvertType.ToUnmanaged, cloneAlpha: true);

        return src.ImageDepth == 8
            ? ResizeBicubic8(src, dstWidth, dstHeight, outputManaged)
            : ResizeBicubic16(src, dstWidth, dstHeight, outputManaged);
    }

    private static void ResizeNearestCore(
    void* srcPtr,
    int srcWidth,
    int srcHeight,
    int srcStride,
    int channels,
    int depth,
    void* dstPtr,
    int dstWidth,
    int dstHeight,
    int dstStride)
    {
        if (depth == 8)
        {
            ResizeNearest8((byte*)srcPtr, srcWidth, srcHeight, srcStride, channels,
                (byte*)dstPtr, dstWidth, dstHeight, dstStride);
            return;
        }

        if (depth == 16)
        {
            ResizeNearest16((ushort*)srcPtr, srcWidth, srcHeight, srcStride / 2, channels,
                (ushort*)dstPtr, dstWidth, dstHeight, dstStride / 2);
            return;
        }

        throw new NotSupportedException();
    }

    private static void ResizeNearest8(
        byte* src, int srcWidth, int srcHeight, int srcStride, int channels,
        byte* dst, int dstWidth, int dstHeight, int dstStride)
    {
        int[] xMap = BuildNearestMap(srcWidth, dstWidth);
        int[] yMap = BuildNearestMap(srcHeight, dstHeight);

        for (int y = 0; y < dstHeight; y++)
        {
            byte* dstRow = dst + y * dstStride;
            byte* srcRow = src + yMap[y] * srcStride;

            for (int x = 0; x < dstWidth; x++)
            {
                byte* srcPixel = srcRow + xMap[x] * channels;
                byte* dstPixel = dstRow + x * channels;

                for (int c = 0; c < channels; c++)
                    dstPixel[c] = srcPixel[c];
            }
        }
    }

    private static void ResizeNearest16(
        ushort* src, int srcWidth, int srcHeight, int srcStrideU16, int channels,
        ushort* dst, int dstWidth, int dstHeight, int dstStrideU16)
    {
        int[] xMap = BuildNearestMap(srcWidth, dstWidth);
        int[] yMap = BuildNearestMap(srcHeight, dstHeight);

        for (int y = 0; y < dstHeight; y++)
        {
            ushort* dstRow = dst + y * dstStrideU16;
            ushort* srcRow = src + yMap[y] * srcStrideU16;

            for (int x = 0; x < dstWidth; x++)
            {
                ushort* srcPixel = srcRow + xMap[x] * channels;
                ushort* dstPixel = dstRow + x * channels;

                for (int c = 0; c < channels; c++)
                    dstPixel[c] = srcPixel[c];
            }
        }
    }

    private static void ResizeNearestPlane8(
        byte* src, int srcWidth, int srcHeight, int srcStride,
        byte* dst, int dstWidth, int dstHeight, int dstStride)
    {
        int[] xMap = BuildNearestMap(srcWidth, dstWidth);
        int[] yMap = BuildNearestMap(srcHeight, dstHeight);

        for (int y = 0; y < dstHeight; y++)
        {
            byte* dstRow = dst + y * dstStride;
            byte* srcRow = src + yMap[y] * srcStride;

            for (int x = 0; x < dstWidth; x++)
                dstRow[x] = srcRow[xMap[x]];
        }
    }

    private static int[] BuildNearestMap(int srcSize, int dstSize)
    {
        int[] map = new int[dstSize];
        double scale = (double)srcSize / dstSize;

        for (int i = 0; i < dstSize; i++)
        {
            int srcIndex = (int)((i + 0.5) * scale);
            if (srcIndex >= srcSize) srcIndex = srcSize - 1;
            map[i] = srcIndex;
        }

        return map;
    }

    #endregion

    #region Resize Bicubic

    private static ImageColorDto ResizeBicubic8(
        ImageColorDto src,
        int dstWidth,
        int dstHeight,
        bool outputManaged)
    {
        if (src.HasUnmanagedImage)
        {
            return ResizeBicubic8FromPointer(
                src,
                (byte*)src.Image.ToPointer(),
                src.HasUnmanagedAlpha ? (byte*)src.Alpha.ToPointer() : null,
                dstWidth,
                dstHeight,
                outputManaged);
        }

        fixed (byte* pImage = src.ImageBytes!)
        fixed (byte* pAlpha = src.AlphaBytes ?? Array.Empty<byte>())
        {
            return ResizeBicubic8FromPointer(
                src,
                pImage,
                src.HasManagedAlpha ? pAlpha : null,
                dstWidth,
                dstHeight,
                outputManaged);
        }
    }

    private static ImageColorDto ResizeBicubic8FromPointer(
        ImageColorDto src,
        byte* srcImage,
        byte* srcAlpha,
        int dstWidth,
        int dstHeight,
        bool outputManaged)
    {
        int srcWidth = src.ImageWidth;
        int srcHeight = src.ImageHeight;
        int channels = src.ImageChannel;
        int srcStride = src.GetStrideBytesPerRow();
        int srcAlphaStride = src.GetAlphaStrideBytesPerRow();

        int dstStride = checked(dstWidth * channels);
        int dstImageBytes = checked(dstStride * dstHeight);
        int dstAlphaBytes = src.HasAnyAlpha ? checked(dstWidth * dstHeight) : 0;

        IntPtr dstImage = IntPtr.Zero;
        IntPtr dstAlpha = IntPtr.Zero;
        byte[]? dstImageManaged = null;
        byte[]? dstAlphaManaged = null;

        try
        {
            double scaleX = (double)srcWidth / dstWidth;
            double scaleY = (double)srcHeight / dstHeight;

            if (outputManaged)
            {
                dstImageManaged = new byte[dstImageBytes];
                if (dstAlphaBytes > 0)
                    dstAlphaManaged = new byte[dstAlphaBytes];

                fixed (byte* pDstImage = dstImageManaged)
                fixed (byte* pDstAlpha = dstAlphaManaged ?? Array.Empty<byte>())
                {
                    for (int dy = 0; dy < dstHeight; dy++)
                    {
                        double sy = (dy + 0.5) * scaleY - 0.5;
                        int iy = (int)Math.Floor(sy);
                        double fy = sy - iy;

                        double wy0 = CubicWeight(1 + fy);
                        double wy1 = CubicWeight(fy);
                        double wy2 = CubicWeight(1 - fy);
                        double wy3 = CubicWeight(2 - fy);

                        byte* dstRow = pDstImage + dy * dstStride;
                        byte* dstAlphaRow = dstAlphaManaged != null ? pDstAlpha + dy * dstWidth : null;

                        for (int dx = 0; dx < dstWidth; dx++)
                        {
                            double sx = (dx + 0.5) * scaleX - 0.5;
                            int ix = (int)Math.Floor(sx);
                            double fx = sx - ix;

                            double wx0 = CubicWeight(1 + fx);
                            double wx1 = CubicWeight(fx);
                            double wx2 = CubicWeight(1 - fx);
                            double wx3 = CubicWeight(2 - fx);

                            byte* dstPixel = dstRow + dx * channels;

                            for (int c = 0; c < channels; c++)
                            {
                                double sum = 0.0;
                                double weightSum = 0.0;

                                for (int m = 0; m < 4; m++)
                                {
                                    int syi = Clamp(iy + m - 1, 0, srcHeight - 1);
                                    double wy = m switch
                                    {
                                        0 => wy0,
                                        1 => wy1,
                                        2 => wy2,
                                        _ => wy3
                                    };

                                    byte* srcRow = srcImage + syi * srcStride;

                                    for (int n = 0; n < 4; n++)
                                    {
                                        int sxi = Clamp(ix + n - 1, 0, srcWidth - 1);
                                        double wx = n switch
                                        {
                                            0 => wx0,
                                            1 => wx1,
                                            2 => wx2,
                                            _ => wx3
                                        };

                                        double w = wy * wx;
                                        sum += srcRow[sxi * channels + c] * w;
                                        weightSum += w;
                                    }
                                }

                                if (weightSum != 0)
                                    sum /= weightSum;

                                dstPixel[c] = ClampToByte(sum);
                            }

                            if (dstAlphaRow != null)
                            {
                                double alphaSum = 0.0;
                                double weightSum = 0.0;

                                for (int m = 0; m < 4; m++)
                                {
                                    int syi = Clamp(iy + m - 1, 0, srcHeight - 1);
                                    double wy = m switch
                                    {
                                        0 => wy0,
                                        1 => wy1,
                                        2 => wy2,
                                        _ => wy3
                                    };

                                    byte* srcAlphaRow = srcAlpha != null ? srcAlpha + syi * srcAlphaStride : null;

                                    for (int n = 0; n < 4; n++)
                                    {
                                        int sxi = Clamp(ix + n - 1, 0, srcWidth - 1);
                                        double wx = n switch
                                        {
                                            0 => wx0,
                                            1 => wx1,
                                            2 => wx2,
                                            _ => wx3
                                        };

                                        double w = wy * wx;
                                        alphaSum += (srcAlphaRow != null ? srcAlphaRow[sxi] : 255) * w;
                                        weightSum += w;
                                    }
                                }

                                if (weightSum != 0)
                                    alphaSum /= weightSum;

                                dstAlphaRow[dx] = ClampToByte(alphaSum);
                            }
                        }
                    }
                }
            }
            else
            {
                dstImage = (IntPtr)NativeMemory.Alloc((nuint)dstImageBytes);
                if (dstAlphaBytes > 0)
                    dstAlpha = (IntPtr)NativeMemory.Alloc((nuint)dstAlphaBytes);

                byte* pDstImage = (byte*)dstImage.ToPointer();
                byte* pDstAlpha = dstAlpha != IntPtr.Zero ? (byte*)dstAlpha.ToPointer() : null;

                for (int dy = 0; dy < dstHeight; dy++)
                {
                    double sy = (dy + 0.5) * scaleY - 0.5;
                    int iy = (int)Math.Floor(sy);
                    double fy = sy - iy;

                    double wy0 = CubicWeight(1 + fy);
                    double wy1 = CubicWeight(fy);
                    double wy2 = CubicWeight(1 - fy);
                    double wy3 = CubicWeight(2 - fy);

                    byte* dstRow = pDstImage + dy * dstStride;
                    byte* dstAlphaRow = pDstAlpha != null ? pDstAlpha + dy * dstWidth : null;

                    for (int dx = 0; dx < dstWidth; dx++)
                    {
                        double sx = (dx + 0.5) * scaleX - 0.5;
                        int ix = (int)Math.Floor(sx);
                        double fx = sx - ix;

                        double wx0 = CubicWeight(1 + fx);
                        double wx1 = CubicWeight(fx);
                        double wx2 = CubicWeight(1 - fx);
                        double wx3 = CubicWeight(2 - fx);

                        byte* dstPixel = dstRow + dx * channels;

                        for (int c = 0; c < channels; c++)
                        {
                            double sum = 0.0;
                            double weightSum = 0.0;

                            for (int m = 0; m < 4; m++)
                            {
                                int syi = Clamp(iy + m - 1, 0, srcHeight - 1);
                                double wy = m switch
                                {
                                    0 => wy0,
                                    1 => wy1,
                                    2 => wy2,
                                    _ => wy3
                                };

                                byte* srcRow = srcImage + syi * srcStride;

                                for (int n = 0; n < 4; n++)
                                {
                                    int sxi = Clamp(ix + n - 1, 0, srcWidth - 1);
                                    double wx = n switch
                                    {
                                        0 => wx0,
                                        1 => wx1,
                                        2 => wx2,
                                        _ => wx3
                                    };

                                    double w = wy * wx;
                                    sum += srcRow[sxi * channels + c] * w;
                                    weightSum += w;
                                }
                            }

                            if (weightSum != 0)
                                sum /= weightSum;

                            dstPixel[c] = ClampToByte(sum);
                        }

                        if (dstAlphaRow != null)
                        {
                            double alphaSum = 0.0;
                            double weightSum = 0.0;

                            for (int m = 0; m < 4; m++)
                            {
                                int syi = Clamp(iy + m - 1, 0, srcHeight - 1);
                                double wy = m switch
                                {
                                    0 => wy0,
                                    1 => wy1,
                                    2 => wy2,
                                    _ => wy3
                                };

                                byte* srcAlphaRow = srcAlpha != null ? srcAlpha + syi * srcAlphaStride : null;

                                for (int n = 0; n < 4; n++)
                                {
                                    int sxi = Clamp(ix + n - 1, 0, srcWidth - 1);
                                    double wx = n switch
                                    {
                                        0 => wx0,
                                        1 => wx1,
                                        2 => wx2,
                                        _ => wx3
                                    };

                                    double w = wy * wx;
                                    alphaSum += (srcAlphaRow != null ? srcAlphaRow[sxi] : 255) * w;
                                    weightSum += w;
                                }
                            }

                            if (weightSum != 0)
                                alphaSum /= weightSum;

                            dstAlphaRow[dx] = ClampToByte(alphaSum);
                        }
                    }
                }
            }

            return NewColorDto(
                src,
                dstWidth,
                dstHeight,
                dstImage,
                dstImageManaged,
                dstAlpha,
                dstAlphaManaged,
                dstStride,
                dstAlphaBytes,
                outputManaged);
        }
        catch
        {
            if (dstImage != IntPtr.Zero) NativeMemory.Free(dstImage.ToPointer());
            if (dstAlpha != IntPtr.Zero) NativeMemory.Free(dstAlpha.ToPointer());
            throw;
        }
    }

    private static ImageColorDto ResizeBicubic16(
        ImageColorDto src,
        int dstWidth,
        int dstHeight,
        bool outputManaged)
    {
        if (src.HasUnmanagedImage)
        {
            return ResizeBicubic16FromPointer(
                src,
                (ushort*)src.Image.ToPointer(),
                src.HasUnmanagedAlpha ? (byte*)src.Alpha.ToPointer() : null,
                dstWidth,
                dstHeight,
                outputManaged);
        }

        fixed (byte* pImageBytes = src.ImageBytes!)
        fixed (byte* pAlpha = src.AlphaBytes ?? Array.Empty<byte>())
        {
            return ResizeBicubic16FromPointer(
                src,
                (ushort*)pImageBytes,
                src.HasManagedAlpha ? pAlpha : null,
                dstWidth,
                dstHeight,
                outputManaged);
        }
    }

    private static ImageColorDto ResizeBicubic16FromPointer(
        ImageColorDto src,
        ushort* srcImage,
        byte* srcAlpha,
        int dstWidth,
        int dstHeight,
        bool outputManaged)
    {
        int srcWidth = src.ImageWidth;
        int srcHeight = src.ImageHeight;
        int channels = src.ImageChannel;
        int srcStrideU16 = src.GetStrideBytesPerRow() / 2;
        int srcAlphaStride = src.GetAlphaStrideBytesPerRow();

        int dstStride = checked(dstWidth * channels * 2);
        int dstImageBytes = checked(dstStride * dstHeight);
        int dstAlphaBytes = src.HasAnyAlpha ? checked(dstWidth * dstHeight) : 0;

        IntPtr dstImage = IntPtr.Zero;
        IntPtr dstAlpha = IntPtr.Zero;
        byte[]? dstImageManaged = null;
        byte[]? dstAlphaManaged = null;

        try
        {
            double scaleX = (double)srcWidth / dstWidth;
            double scaleY = (double)srcHeight / dstHeight;

            if (outputManaged)
            {
                dstImageManaged = new byte[dstImageBytes];
                if (dstAlphaBytes > 0)
                    dstAlphaManaged = new byte[dstAlphaBytes];

                fixed (byte* pDstImageBytes = dstImageManaged)
                fixed (byte* pDstAlpha = dstAlphaManaged ?? Array.Empty<byte>())
                {
                    ushort* pDstImage = (ushort*)pDstImageBytes;

                    for (int dy = 0; dy < dstHeight; dy++)
                    {
                        double sy = (dy + 0.5) * scaleY - 0.5;
                        int iy = (int)Math.Floor(sy);
                        double fy = sy - iy;

                        double wy0 = CubicWeight(1 + fy);
                        double wy1 = CubicWeight(fy);
                        double wy2 = CubicWeight(1 - fy);
                        double wy3 = CubicWeight(2 - fy);

                        ushort* dstRow = pDstImage + dy * (dstStride / 2);
                        byte* dstAlphaRow = dstAlphaManaged != null ? pDstAlpha + dy * dstWidth : null;

                        for (int dx = 0; dx < dstWidth; dx++)
                        {
                            double sx = (dx + 0.5) * scaleX - 0.5;
                            int ix = (int)Math.Floor(sx);
                            double fx = sx - ix;

                            double wx0 = CubicWeight(1 + fx);
                            double wx1 = CubicWeight(fx);
                            double wx2 = CubicWeight(1 - fx);
                            double wx3 = CubicWeight(2 - fx);

                            ushort* dstPixel = dstRow + dx * channels;

                            for (int c = 0; c < channels; c++)
                            {
                                double sum = 0.0;
                                double weightSum = 0.0;

                                for (int m = 0; m < 4; m++)
                                {
                                    int syi = Clamp(iy + m - 1, 0, srcHeight - 1);
                                    double wy = m switch
                                    {
                                        0 => wy0,
                                        1 => wy1,
                                        2 => wy2,
                                        _ => wy3
                                    };

                                    ushort* srcRow = srcImage + syi * srcStrideU16;

                                    for (int n = 0; n < 4; n++)
                                    {
                                        int sxi = Clamp(ix + n - 1, 0, srcWidth - 1);
                                        double wx = n switch
                                        {
                                            0 => wx0,
                                            1 => wx1,
                                            2 => wx2,
                                            _ => wx3
                                        };

                                        double w = wy * wx;
                                        sum += srcRow[sxi * channels + c] * w;
                                        weightSum += w;
                                    }
                                }

                                if (weightSum != 0)
                                    sum /= weightSum;

                                dstPixel[c] = ClampToUShort(sum);
                            }

                            if (dstAlphaRow != null)
                            {
                                double alphaSum = 0.0;
                                double weightSum = 0.0;

                                for (int m = 0; m < 4; m++)
                                {
                                    int syi = Clamp(iy + m - 1, 0, srcHeight - 1);
                                    double wy = m switch
                                    {
                                        0 => wy0,
                                        1 => wy1,
                                        2 => wy2,
                                        _ => wy3
                                    };

                                    byte* srcAlphaRow = srcAlpha != null ? srcAlpha + syi * srcAlphaStride : null;

                                    for (int n = 0; n < 4; n++)
                                    {
                                        int sxi = Clamp(ix + n - 1, 0, srcWidth - 1);
                                        double wx = n switch
                                        {
                                            0 => wx0,
                                            1 => wx1,
                                            2 => wx2,
                                            _ => wx3
                                        };

                                        double w = wy * wx;
                                        alphaSum += (srcAlphaRow != null ? srcAlphaRow[sxi] : 255) * w;
                                        weightSum += w;
                                    }
                                }

                                if (weightSum != 0)
                                    alphaSum /= weightSum;

                                dstAlphaRow[dx] = ClampToByte(alphaSum);
                            }
                        }
                    }
                }
            }
            else
            {
                dstImage = (IntPtr)NativeMemory.Alloc((nuint)dstImageBytes);
                if (dstAlphaBytes > 0)
                    dstAlpha = (IntPtr)NativeMemory.Alloc((nuint)dstAlphaBytes);

                ushort* pDstImage = (ushort*)dstImage.ToPointer();
                byte* pDstAlpha = dstAlpha != IntPtr.Zero ? (byte*)dstAlpha.ToPointer() : null;

                for (int dy = 0; dy < dstHeight; dy++)
                {
                    double sy = (dy + 0.5) * scaleY - 0.5;
                    int iy = (int)Math.Floor(sy);
                    double fy = sy - iy;

                    double wy0 = CubicWeight(1 + fy);
                    double wy1 = CubicWeight(fy);
                    double wy2 = CubicWeight(1 - fy);
                    double wy3 = CubicWeight(2 - fy);

                    ushort* dstRow = pDstImage + dy * (dstStride / 2);
                    byte* dstAlphaRow = pDstAlpha != null ? pDstAlpha + dy * dstWidth : null;

                    for (int dx = 0; dx < dstWidth; dx++)
                    {
                        double sx = (dx + 0.5) * scaleX - 0.5;
                        int ix = (int)Math.Floor(sx);
                        double fx = sx - ix;

                        double wx0 = CubicWeight(1 + fx);
                        double wx1 = CubicWeight(fx);
                        double wx2 = CubicWeight(1 - fx);
                        double wx3 = CubicWeight(2 - fx);

                        ushort* dstPixel = dstRow + dx * channels;

                        for (int c = 0; c < channels; c++)
                        {
                            double sum = 0.0;
                            double weightSum = 0.0;

                            for (int m = 0; m < 4; m++)
                            {
                                int syi = Clamp(iy + m - 1, 0, srcHeight - 1);
                                double wy = m switch
                                {
                                    0 => wy0,
                                    1 => wy1,
                                    2 => wy2,
                                    _ => wy3
                                };

                                ushort* srcRow = srcImage + syi * srcStrideU16;

                                for (int n = 0; n < 4; n++)
                                {
                                    int sxi = Clamp(ix + n - 1, 0, srcWidth - 1);
                                    double wx = n switch
                                    {
                                        0 => wx0,
                                        1 => wx1,
                                        2 => wx2,
                                        _ => wx3
                                    };

                                    double w = wy * wx;
                                    sum += srcRow[sxi * channels + c] * w;
                                    weightSum += w;
                                }
                            }

                            if (weightSum != 0)
                                sum /= weightSum;

                            dstPixel[c] = ClampToUShort(sum);
                        }

                        if (dstAlphaRow != null)
                        {
                            double alphaSum = 0.0;
                            double weightSum = 0.0;

                            for (int m = 0; m < 4; m++)
                            {
                                int syi = Clamp(iy + m - 1, 0, srcHeight - 1);
                                double wy = m switch
                                {
                                    0 => wy0,
                                    1 => wy1,
                                    2 => wy2,
                                    _ => wy3
                                };

                                byte* srcAlphaRow = srcAlpha != null ? srcAlpha + syi * srcAlphaStride : null;

                                for (int n = 0; n < 4; n++)
                                {
                                    int sxi = Clamp(ix + n - 1, 0, srcWidth - 1);
                                    double wx = n switch
                                    {
                                        0 => wx0,
                                        1 => wx1,
                                        2 => wx2,
                                        _ => wx3
                                    };

                                    double w = wy * wx;
                                    alphaSum += (srcAlphaRow != null ? srcAlphaRow[sxi] : 255) * w;
                                    weightSum += w;
                                }
                            }

                            if (weightSum != 0)
                                alphaSum /= weightSum;

                            dstAlphaRow[dx] = ClampToByte(alphaSum);
                        }
                    }
                }
            }

            return NewColorDto(
                src,
                dstWidth,
                dstHeight,
                dstImage,
                dstImageManaged,
                dstAlpha,
                dstAlphaManaged,
                dstStride,
                dstAlphaBytes,
                outputManaged);
        }
        catch
        {
            if (dstImage != IntPtr.Zero) NativeMemory.Free(dstImage.ToPointer());
            if (dstAlpha != IntPtr.Zero) NativeMemory.Free(dstAlpha.ToPointer());
            throw;
        }
    }

    #endregion

    #region Bicubic Helpers

    private static int Clamp(int value, int min, int max)
    {
        if (value < min) return min;
        if (value > max) return max;
        return value;
    }

    private static byte ClampToByte(double value)
    {
        if (value <= 0) return 0;
        if (value >= 255) return 255;
        return (byte)(value + 0.5);
    }

    private static ushort ClampToUShort(double value)
    {
        if (value <= 0) return 0;
        if (value >= 65535) return 65535;
        return (ushort)(value + 0.5);
    }

    private static double CubicWeight(double x)
    {
        x = Math.Abs(x);
        const double a = -0.5; // Catmull-Rom

        if (x <= 1.0)
            return (a + 2) * x * x * x - (a + 3) * x * x + 1.0;

        if (x < 2.0)
            return a * x * x * x - 5 * a * x * x + 8 * a * x - 4 * a;

        return 0.0;
    }

    #endregion

    #region Utility

    /// <summary>
    /// 将角度归一化到 0 / 90 / 180 / 270。
    /// </summary>
    private static int NormalizeAngle(int angle)
    {
        angle %= 360;
        if (angle < 0)
            angle += 360;

        if (angle != 0 && angle != 90 && angle != 180 && angle != 270)
            throw new ArgumentOutOfRangeException(nameof(angle), "Only 0 / 90 / 180 / 270 are supported.");

        return angle;
    }



    #endregion
}
using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

public static unsafe class ImageDataDtoTransform
{
    #region 旋转 / 翻转


    /// <summary>
    /// 根据 MemoryConvertType 决定输出是否使用托管内存。
    /// </summary>
    private static bool ShouldOutputManaged(ImageDataDto src, MemoryConvertType memoryConvertType)
    {
        return memoryConvertType switch
        {
            MemoryConvertType.AsSame => src.HasManagedImage,
            MemoryConvertType.ToManaged => true,
            MemoryConvertType.ToUnmanaged => false,
            _ => throw new ArgumentOutOfRangeException(nameof(memoryConvertType))
        };
    }

    /// <summary>
    /// 将任意指针按 byte* 返回；允许传入 null。
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static byte* ToBytePtr(void* ptr)
    {
        return ptr == null ? null : (byte*)ptr;
    }

    private static int NormalizeAngle(int angle)
    {
        angle %= 360;
        if (angle < 0)
            angle += 360;

        if (angle != 0 && angle != 90 && angle != 180 && angle != 270)
            throw new ArgumentOutOfRangeException(nameof(angle), "Only 0/90/180/270 are supported.");

        return angle;
    }

    #region Rotate

    /// <summary>
    /// 逆时针旋转 90°。
    /// 坐标映射： (x, y) → (H - 1 - y, x)
    /// </summary>
    public static ImageDataDto Rotate90CCW(
        ImageDataDto src,
        MemoryConvertType memoryConvertType = MemoryConvertType.AsSame)
    {
        return Rotate(src, 90, RotationDirection.CCW, memoryConvertType);
    }

    /// <summary>
    /// 顺时针旋转 90°。
    /// 等价于逆时针旋转 270°。
    /// 坐标映射： (x, y) → (y, W - 1 - x)
    /// </summary>
    public static ImageDataDto Rotate90CW(
        ImageDataDto src,
        MemoryConvertType memoryConvertType = MemoryConvertType.AsSame)
    {
        return Rotate(src, 90, RotationDirection.CW, memoryConvertType);
    }

    /// <summary>
    /// 旋转 180°。
    /// 坐标映射： (x, y) → (W - 1 - x, H - 1 - y)
    /// </summary>
    public static ImageDataDto Rotate180(
        ImageDataDto src,
        MemoryConvertType memoryConvertType = MemoryConvertType.AsSame)
    {
        return Rotate(src, 180, RotationDirection.CCW, memoryConvertType);
    }

    /// <summary>
    /// 逆时针旋转 270°。
    /// 坐标映射： (x, y) → (y, W - 1 - x)
    /// </summary>
    public static ImageDataDto Rotate270CCW(
        ImageDataDto src,
        MemoryConvertType memoryConvertType = MemoryConvertType.AsSame)
    {
        return Rotate(src, 270, RotationDirection.CCW, memoryConvertType);
    }

    /// <summary>
    /// 顺时针旋转 270°。
    /// 等价于逆时针旋转 90°。
    /// 坐标映射： (x, y) → (H - 1 - y, x)
    /// </summary>
    public static ImageDataDto Rotate270CW(
        ImageDataDto src,
        MemoryConvertType memoryConvertType = MemoryConvertType.AsSame)
    {
        return Rotate(src, 270, RotationDirection.CW, memoryConvertType);
    }

    /// <summary>
    /// 兼容旧接口：默认按逆时针 90° 处理。
    /// </summary>
    [Obsolete("Use Rotate90CCW instead.")]
    public static ImageDataDto Rotate90(
        ImageDataDto src,
        MemoryConvertType memoryConvertType = MemoryConvertType.AsSame)
    {
        return Rotate90CCW(src, memoryConvertType);
    }

    /// <summary>
    /// 兼容旧接口：默认按逆时针 270° 处理。
    /// </summary>
    [Obsolete("Use Rotate270CCW instead.")]
    public static ImageDataDto Rotate270(
        ImageDataDto src,
        MemoryConvertType memoryConvertType = MemoryConvertType.AsSame)
    {
        return Rotate270CCW(src, memoryConvertType);
    }

    /// <summary>
    /// 图像旋转统一入口。
    ///
    /// 坐标系说明：
    /// - 原点在左上角
    /// - X 向右
    /// - Y 向下
    ///
    /// 角度说明：
    /// - 仅支持 0 / 90 / 180 / 270
    /// - direction 指定顺时针或逆时针
    ///
    /// 内部实现统一换算为“逆时针 CCW”角度：
    /// - CW 90°  == CCW 270°
    /// - CW 270° == CCW 90°
    ///
    /// 输出内存由 memoryConvertType 决定：
    /// - AsSame      : 与输入主图内存类型一致
    /// - ToManaged   : 输出托管 byte[]
    /// - ToUnmanaged : 输出非托管内存
    /// </summary>
    public static ImageDataDto Rotate(
        ImageDataDto src,
        int angle,
        RotationDirection direction = RotationDirection.CCW,
        MemoryConvertType memoryConvertType = MemoryConvertType.AsSame)
    {
        ImageDataDtoHelper.Validate(src);

        angle = NormalizeAngle(angle);

        int ccwAngle = direction switch
        {
            RotationDirection.CCW => angle,
            RotationDirection.CW => (360 - angle) % 360,
            _ => throw new ArgumentOutOfRangeException(nameof(direction))
        };

        if (ccwAngle == 0)
            return ImageDataDtoHelper.Clone(src, memoryConvertType);

        bool outputManaged = ShouldOutputManaged(src, memoryConvertType);

        if (src.HasUnmanagedImage)
        {
            return RotateFromPointer(
                src,
                src.Image.ToPointer(),
                src.HasUnmanagedAlpha ? src.Alpha.ToPointer() : null,
                ccwAngle,
                outputManaged);
        }

        fixed (byte* pImage = src.ImageBytes!)
        fixed (byte* pAlpha = src.AlphaBytes ?? Array.Empty<byte>())
        {
            return RotateFromPointer(
                src,
                pImage,
                src.HasManagedAlpha ? pAlpha : null,
                ccwAngle,
                outputManaged);
        }
    }

    private static ImageDataDto RotateFromPointer(
        ImageDataDto src,
        void* srcImagePtr,
        void* srcAlphaPtr,
        int angle,
        bool outputManaged)
    {
        int srcStride = ImageDataDtoHelper.GetStrideBytesPerRow(src);
        int srcAlphaStride = ImageDataDtoHelper.GetAlphaStrideBytesPerRow(src);
        int bytesPerPixel = checked(src.ImageChannel * (src.ImageDepth / 8));

        int dstWidth = (angle == 90 || angle == 270) ? src.ImageHeight : src.ImageWidth;
        int dstHeight = (angle == 90 || angle == 270) ? src.ImageWidth : src.ImageHeight;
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
                    RotateCore(
                        (byte*)srcImagePtr,
                        src.ImageWidth,
                        src.ImageHeight,
                        srcStride,
                        bytesPerPixel,
                        ToBytePtr(srcAlphaPtr),
                        srcAlphaStride,
                        pDstImage,
                        dstWidth,
                        dstHeight,
                        dstStride,
                        dstAlphaManaged != null ? pDstAlpha : null,
                        dstWidth,
                        angle);
                }
            }
            else
            {
                dstImage = (IntPtr)NativeMemory.Alloc((nuint)dstImageBytes);
                if (dstAlphaBytes > 0)
                    dstAlpha = (IntPtr)NativeMemory.Alloc((nuint)dstAlphaBytes);

                RotateCore(
                    (byte*)srcImagePtr,
                    src.ImageWidth,
                    src.ImageHeight,
                    srcStride,
                    bytesPerPixel,
                    ToBytePtr(srcAlphaPtr),
                    srcAlphaStride,
                    (byte*)dstImage,
                    dstWidth,
                    dstHeight,
                    dstStride,
                    dstAlpha != IntPtr.Zero ? (byte*)dstAlpha : null,
                    dstWidth,
                    angle);
            }

            return new ImageDataDto
            {
                ImageWidth = dstWidth,
                ImageHeight = dstHeight,
                ImageDepth = src.ImageDepth,
                RealDepth = src.RealDepth,
                Image = dstImage,
                ImageBytes = dstImageManaged,
                Alpha = dstAlpha,
                AlphaBytes = dstAlphaManaged,
                ImageChannel = src.ImageChannel,
                StrideBytesPerRow = dstStride,
                ImageMemoryMode = outputManaged ? ImageMemoryMode.Managed : ImageMemoryMode.Owned,
                AlphaMemoryMode = dstAlphaBytes > 0
                    ? (outputManaged ? ImageMemoryMode.Managed : ImageMemoryMode.Owned)
                    : ImageMemoryMode.None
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

    /// <summary>
    /// 核心旋转算法。
    ///
    /// 坐标系：
    /// - 原点在左上角
    /// - x 向右
    /// - y 向下
    ///
    /// angle 统一按“逆时针 CCW”解释：
    /// - 90°  : (sx, sy) → (H - 1 - sy, sx)
    /// - 180° : (sx, sy) → (W - 1 - sx, H - 1 - sy)
    /// - 270° : (sx, sy) → (sy, W - 1 - sx)
    /// </summary>
    private static void RotateCore(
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
        int angle)
    {
        for (int sy = 0; sy < srcHeight; sy++)
        {
            byte* srcRow = srcImage + sy * srcStride;
            byte* srcAlphaRow = srcAlpha != null ? srcAlpha + sy * srcAlphaStride : null;

            for (int sx = 0; sx < srcWidth; sx++)
            {
                int dx, dy;
                switch (angle)
                {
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
                        dx = sx;
                        dy = sy;
                        break;
                }

                byte* srcPixel = srcRow + sx * bytesPerPixel;
                byte* dstPixel = dstImage + dy * dstStride + dx * bytesPerPixel;

                for (int b = 0; b < bytesPerPixel; b++)
                {
                    dstPixel[b] = srcPixel[b];
                }

                if (srcAlphaRow != null && dstAlpha != null)
                {
                    dstAlpha[dy * dstAlphaStride + dx] = srcAlphaRow[sx];
                }
            }
        }
    }

    #endregion

    #region Flip

    /// <summary>
    /// 水平翻转。
    /// 以图像垂直中线为镜像轴，左右镜像。
    /// 坐标映射： (x, y) → (W - 1 - x, y)
    /// </summary>
    public static ImageDataDto FlipHorizontal(
        ImageDataDto src,
        MemoryConvertType memoryConvertType = MemoryConvertType.AsSame)
    {
        ImageDataDtoHelper.Validate(src);

        bool outputManaged = ShouldOutputManaged(src, memoryConvertType);

        if (src.HasUnmanagedImage)
        {
            return FlipHorizontalFromPointer(
                src,
                src.Image.ToPointer(),
                src.HasUnmanagedAlpha ? src.Alpha.ToPointer() : null,
                outputManaged);
        }

        fixed (byte* pImage = src.ImageBytes!)
        fixed (byte* pAlpha = src.AlphaBytes ?? Array.Empty<byte>())
        {
            return FlipHorizontalFromPointer(
                src,
                pImage,
                src.HasManagedAlpha ? pAlpha : null,
                outputManaged);
        }
    }

    /// <summary>
    /// 垂直翻转。
    /// 以图像水平中线为镜像轴，上下镜像。
    /// 坐标映射： (x, y) → (x, H - 1 - y)
    /// </summary>
    public static ImageDataDto FlipVertical(
        ImageDataDto src,
        MemoryConvertType memoryConvertType = MemoryConvertType.AsSame)
    {
        ImageDataDtoHelper.Validate(src);

        bool outputManaged = ShouldOutputManaged(src, memoryConvertType);

        if (src.HasUnmanagedImage)
        {
            return FlipVerticalFromPointer(
                src,
                src.Image.ToPointer(),
                src.HasUnmanagedAlpha ? src.Alpha.ToPointer() : null,
                outputManaged);
        }

        fixed (byte* pImage = src.ImageBytes!)
        fixed (byte* pAlpha = src.AlphaBytes ?? Array.Empty<byte>())
        {
            return FlipVerticalFromPointer(
                src,
                pImage,
                src.HasManagedAlpha ? pAlpha : null,
                outputManaged);
        }
    }

    private static ImageDataDto FlipHorizontalFromPointer(
        ImageDataDto src,
        void* srcImagePtr,
        void* srcAlphaPtr,
        bool outputManaged)
    {
        int srcStride = ImageDataDtoHelper.GetStrideBytesPerRow(src);
        int srcAlphaStride = ImageDataDtoHelper.GetAlphaStrideBytesPerRow(src);
        int bytesPerPixel = checked(src.ImageChannel * (src.ImageDepth / 8));

        int dstWidth = src.ImageWidth;
        int dstHeight = src.ImageHeight;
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
                    FlipHorizontalCore(
                        (byte*)srcImagePtr,
                        src.ImageWidth,
                        src.ImageHeight,
                        srcStride,
                        bytesPerPixel,
                        ToBytePtr(srcAlphaPtr),
                        srcAlphaStride,
                        pDstImage,
                        dstStride,
                        dstAlphaManaged != null ? pDstAlpha : null,
                        dstWidth);
                }
            }
            else
            {
                dstImage = (IntPtr)NativeMemory.Alloc((nuint)dstImageBytes);
                if (dstAlphaBytes > 0)
                    dstAlpha = (IntPtr)NativeMemory.Alloc((nuint)dstAlphaBytes);

                FlipHorizontalCore(
                    (byte*)srcImagePtr,
                    src.ImageWidth,
                    src.ImageHeight,
                    srcStride,
                    bytesPerPixel,
                    ToBytePtr(srcAlphaPtr),
                    srcAlphaStride,
                    (byte*)dstImage,
                    dstStride,
                    dstAlpha != IntPtr.Zero ? (byte*)dstAlpha : null,
                    dstWidth);
            }

            return new ImageDataDto
            {
                ImageWidth = dstWidth,
                ImageHeight = dstHeight,
                ImageDepth = src.ImageDepth,
                RealDepth = src.RealDepth,
                Image = dstImage,
                ImageBytes = dstImageManaged,
                Alpha = dstAlpha,
                AlphaBytes = dstAlphaManaged,
                ImageChannel = src.ImageChannel,
                StrideBytesPerRow = dstStride,
                ImageMemoryMode = outputManaged ? ImageMemoryMode.Managed : ImageMemoryMode.Owned,
                AlphaMemoryMode = dstAlphaBytes > 0
                    ? (outputManaged ? ImageMemoryMode.Managed : ImageMemoryMode.Owned)
                    : ImageMemoryMode.None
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

    private static ImageDataDto FlipVerticalFromPointer(
        ImageDataDto src,
        void* srcImagePtr,
        void* srcAlphaPtr,
        bool outputManaged)
    {
        int srcStride = ImageDataDtoHelper.GetStrideBytesPerRow(src);
        int srcAlphaStride = ImageDataDtoHelper.GetAlphaStrideBytesPerRow(src);
        int bytesPerPixel = checked(src.ImageChannel * (src.ImageDepth / 8));

        int dstWidth = src.ImageWidth;
        int dstHeight = src.ImageHeight;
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
                    FlipVerticalCore(
                        (byte*)srcImagePtr,
                        src.ImageWidth,
                        src.ImageHeight,
                        srcStride,
                        bytesPerPixel,
                        ToBytePtr(srcAlphaPtr),
                        srcAlphaStride,
                        pDstImage,
                        dstStride,
                        dstAlphaManaged != null ? pDstAlpha : null,
                        dstWidth);
                }
            }
            else
            {
                dstImage = (IntPtr)NativeMemory.Alloc((nuint)dstImageBytes);
                if (dstAlphaBytes > 0)
                    dstAlpha = (IntPtr)NativeMemory.Alloc((nuint)dstAlphaBytes);

                FlipVerticalCore(
                    (byte*)srcImagePtr,
                    src.ImageWidth,
                    src.ImageHeight,
                    srcStride,
                    bytesPerPixel,
                    ToBytePtr(srcAlphaPtr),
                    srcAlphaStride,
                    (byte*)dstImage,
                    dstStride,
                    dstAlpha != IntPtr.Zero ? (byte*)dstAlpha : null,
                    dstWidth);
            }

            return new ImageDataDto
            {
                ImageWidth = dstWidth,
                ImageHeight = dstHeight,
                ImageDepth = src.ImageDepth,
                RealDepth = src.RealDepth,
                Image = dstImage,
                ImageBytes = dstImageManaged,
                Alpha = dstAlpha,
                AlphaBytes = dstAlphaManaged,
                ImageChannel = src.ImageChannel,
                StrideBytesPerRow = dstStride,
                ImageMemoryMode = outputManaged ? ImageMemoryMode.Managed : ImageMemoryMode.Owned,
                AlphaMemoryMode = dstAlphaBytes > 0
                    ? (outputManaged ? ImageMemoryMode.Managed : ImageMemoryMode.Owned)
                    : ImageMemoryMode.None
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

    private static void FlipHorizontalCore(
        byte* srcImage,
        int width,
        int height,
        int srcStride,
        int bytesPerPixel,
        byte* srcAlpha,
        int srcAlphaStride,
        byte* dstImage,
        int dstStride,
        byte* dstAlpha,
        int dstAlphaStride)
    {
        for (int y = 0; y < height; y++)
        {
            byte* srcRow = srcImage + y * srcStride;
            byte* dstRow = dstImage + y * dstStride;

            byte* srcAlphaRow = srcAlpha != null ? srcAlpha + y * srcAlphaStride : null;
            byte* dstAlphaRow = dstAlpha != null ? dstAlpha + y * dstAlphaStride : null;

            for (int x = 0; x < width; x++)
            {
                int dx = width - 1 - x;

                byte* srcPixel = srcRow + x * bytesPerPixel;
                byte* dstPixel = dstRow + dx * bytesPerPixel;

                for (int b = 0; b < bytesPerPixel; b++)
                {
                    dstPixel[b] = srcPixel[b];
                }

                if (srcAlphaRow != null && dstAlphaRow != null)
                {
                    dstAlphaRow[dx] = srcAlphaRow[x];
                }
            }
        }
    }

    private static void FlipVerticalCore(
        byte* srcImage,
        int width,
        int height,
        int srcStride,
        int bytesPerPixel,
        byte* srcAlpha,
        int srcAlphaStride,
        byte* dstImage,
        int dstStride,
        byte* dstAlpha,
        int dstAlphaStride)
    {
        for (int y = 0; y < height; y++)
        {
            int dy = height - 1 - y;

            byte* srcRow = srcImage + y * srcStride;
            byte* dstRow = dstImage + dy * dstStride;

            for (int x = 0; x < width; x++)
            {
                byte* srcPixel = srcRow + x * bytesPerPixel;
                byte* dstPixel = dstRow + x * bytesPerPixel;

                for (int b = 0; b < bytesPerPixel; b++)
                {
                    dstPixel[b] = srcPixel[b];
                }
            }

            if (srcAlpha != null && dstAlpha != null)
            {
                byte* srcAlphaRow = srcAlpha + y * srcAlphaStride;
                byte* dstAlphaRow = dstAlpha + dy * dstAlphaStride;

                for (int x = 0; x < width; x++)
                {
                    dstAlphaRow[x] = srcAlphaRow[x];
                }
            }
        }
    }

    #endregion

    #region RotateAndFlip

    /// <summary>
    /// 图像旋转 + 翻转。
    ///
    /// rotation 按逆时针 CCW 解释，仅支持 0 / 90 / 180 / 270。
    /// flipX 表示旋转后再做水平翻转。
    /// flipY 表示旋转后再做垂直翻转。
    /// </summary>
    public static ImageDataDto RotateAndFlip(
        ImageDataDto src,
        int rotation,
        bool flipX,
        bool flipY,
        MemoryConvertType memoryConvertType = MemoryConvertType.AsSame)
    {
        ImageDataDtoHelper.Validate(src);

        rotation = NormalizeAngle(rotation);

        if (rotation == 0 && !flipX && !flipY)
            return ImageDataDtoHelper.Clone(src, memoryConvertType);

        bool outputManaged = ShouldOutputManaged(src, memoryConvertType);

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

    private static ImageDataDto RotateAndFlipFromPointer(
        ImageDataDto src,
        void* srcImagePtr,
        void* srcAlphaPtr,
        int rotation,
        bool flipX,
        bool flipY,
        bool outputManaged)
    {
        int srcStride = ImageDataDtoHelper.GetStrideBytesPerRow(src);
        int srcAlphaStride = ImageDataDtoHelper.GetAlphaStrideBytesPerRow(src);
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
                        ToBytePtr(srcAlphaPtr),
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
                    ToBytePtr(srcAlphaPtr),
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

            return new ImageDataDto
            {
                ImageWidth = dstWidth,
                ImageHeight = dstHeight,
                ImageDepth = src.ImageDepth,
                RealDepth = src.RealDepth,
                Image = dstImage,
                ImageBytes = dstImageManaged,
                Alpha = dstAlpha,
                AlphaBytes = dstAlphaManaged,
                ImageChannel = src.ImageChannel,
                StrideBytesPerRow = dstStride,
                ImageMemoryMode = outputManaged ? ImageMemoryMode.Managed : ImageMemoryMode.Owned,
                AlphaMemoryMode = dstAlphaBytes > 0
                    ? (outputManaged ? ImageMemoryMode.Managed : ImageMemoryMode.Owned)
                    : ImageMemoryMode.None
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

    /// <summary>
    /// 核心旋转 + 翻转算法。
    ///
    /// rotation 统一按逆时针 CCW 解释：
    /// - 0°   : (sx, sy) → (sx, sy)
    /// - 90°  : (sx, sy) → (H - 1 - sy, sx)
    /// - 180° : (sx, sy) → (W - 1 - sx, H - 1 - sy)
    /// - 270° : (sx, sy) → (sy, W - 1 - sx)
    ///
    /// 翻转在旋转后的目标坐标上执行：
    /// - flipX : dx = dstWidth - 1 - dx
    /// - flipY : dy = dstHeight - 1 - dy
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

                for (int b = 0; b < bytesPerPixel; b++)
                {
                    dstPixel[b] = srcPixel[b];
                }

                if (srcAlphaRow != null && dstAlpha != null)
                {
                    dstAlpha[dy * dstAlphaStride + dx] = srcAlphaRow[sx];
                }
            }
        }
    }

    #endregion

    #endregion

    #region 缩放
    #region 缩放

    public static ImageDataDto ResizeAdaptive(
        ImageDataDto src,
        int dstWidth,
        int dstHeight,
        bool outputManaged = false)
    {
        if (src == null) throw new ArgumentNullException(nameof(src));
        if (dstWidth <= 0) throw new ArgumentOutOfRangeException(nameof(dstWidth));
        if (dstHeight <= 0) throw new ArgumentOutOfRangeException(nameof(dstHeight));

        ImageDataDtoHelper.Validate(src);

        double scaleX = (double)dstWidth / src.ImageWidth;
        double scaleY = (double)dstHeight / src.ImageHeight;
        double minScale = Math.Min(scaleX, scaleY);

        long srcPixels = (long)src.ImageWidth * src.ImageHeight;

        bool useNearest =
            minScale <= 0.5 ||
            (srcPixels >= 4096L * 4096L && minScale < 1.0);

        if (useNearest)
        {
            return ResizeNearest(src, dstWidth, dstHeight, outputManaged);
        }

        return ScaleBicubic(src, dstWidth, dstHeight, outputManaged);
    }

    public static ImageDataDto Resize(
        ImageDataDto src,
        int dstWidth,
        int dstHeight,
        ImageResizeMode mode,
        bool outputManaged = false)
    {
        return mode switch
        {
            ImageResizeMode.Nearest => ResizeNearest(src, dstWidth, dstHeight, outputManaged),
            ImageResizeMode.Bicubic => ScaleBicubic(src, dstWidth, dstHeight, outputManaged),
            _ => ResizeAdaptive(src, dstWidth, dstHeight, outputManaged),
        };
    }

    public static ImageDataDto ResizeNearest(
        ImageDataDto src,
        int dstWidth,
        int dstHeight,
        bool outputManaged = false)
    {
        if (src == null) throw new ArgumentNullException(nameof(src));
        if (dstWidth <= 0) throw new ArgumentOutOfRangeException(nameof(dstWidth));
        if (dstHeight <= 0) throw new ArgumentOutOfRangeException(nameof(dstHeight));
        if (src.ImageDepth != 8 && src.ImageDepth != 16)
            throw new NotSupportedException("Only 8/16-bit images are supported.");

        ImageDataDtoHelper.Validate(src);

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

    private static ImageDataDto ResizeNearestFromPointer(
        ImageDataDto src,
        void* srcImagePtr,
        void* srcAlphaPtr,
        int dstWidth,
        int dstHeight,
        bool outputManaged)
    {
        int srcStride = ImageDataDtoHelper.GetStrideBytesPerRow(src);
        int srcAlphaStride = ImageDataDtoHelper.GetAlphaStrideBytesPerRow(src);

        int bytesPerSample = src.ImageDepth / 8;
        int bytesPerPixel = checked(src.ImageChannel * bytesPerSample);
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
                    ResizeNearestCore(
                        srcImagePtr,
                        src.ImageWidth,
                        src.ImageHeight,
                        srcStride,
                        src.ImageChannel,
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

                if (dstAlphaBytes > 0)
                    dstAlpha = (IntPtr)NativeMemory.Alloc((nuint)dstAlphaBytes);

                ResizeNearestCore(
                    srcImagePtr,
                    src.ImageWidth,
                    src.ImageHeight,
                    srcStride,
                    src.ImageChannel,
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
                        (byte*)dstAlpha,
                        dstWidth,
                        dstHeight,
                        dstWidth);
                }
            }

            return new ImageDataDto
            {
                ImageWidth = dstWidth,
                ImageHeight = dstHeight,
                ImageDepth = src.ImageDepth,
                RealDepth = src.RealDepth,
                Image = dstImage,
                ImageBytes = dstImageManaged,
                Alpha = dstAlpha,
                AlphaBytes = dstAlphaManaged,
                ImageChannel = src.ImageChannel,
                StrideBytesPerRow = dstStride,
                ImageMemoryMode = outputManaged ? ImageMemoryMode.Managed : ImageMemoryMode.Owned,
                AlphaMemoryMode = dstAlphaBytes > 0
                    ? (outputManaged ? ImageMemoryMode.Managed : ImageMemoryMode.Owned)
                    : ImageMemoryMode.None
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
            ResizeNearest8(
                (byte*)srcPtr,
                srcWidth,
                srcHeight,
                srcStride,
                channels,
                (byte*)dstPtr,
                dstWidth,
                dstHeight,
                dstStride);
            return;
        }

        if (depth == 16)
        {
            ResizeNearest16(
                (ushort*)srcPtr,
                srcWidth,
                srcHeight,
                srcStride / 2,
                channels,
                (ushort*)dstPtr,
                dstWidth,
                dstHeight,
                dstStride / 2);
            return;
        }

        throw new NotSupportedException("Only 8/16-bit images are supported.");
    }

    private static void ResizeNearest8(
        byte* src,
        int srcWidth,
        int srcHeight,
        int srcStride,
        int channels,
        byte* dst,
        int dstWidth,
        int dstHeight,
        int dstStride)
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
                {
                    dstPixel[c] = srcPixel[c];
                }
            }
        }
    }

    private static void ResizeNearest16(
        ushort* src,
        int srcWidth,
        int srcHeight,
        int srcStrideU16,
        int channels,
        ushort* dst,
        int dstWidth,
        int dstHeight,
        int dstStrideU16)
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
                {
                    dstPixel[c] = srcPixel[c];
                }
            }
        }
    }

    private static void ResizeNearestPlane8(
        byte* src,
        int srcWidth,
        int srcHeight,
        int srcStride,
        byte* dst,
        int dstWidth,
        int dstHeight,
        int dstStride)
    {
        int[] xMap = BuildNearestMap(srcWidth, dstWidth);
        int[] yMap = BuildNearestMap(srcHeight, dstHeight);

        for (int y = 0; y < dstHeight; y++)
        {
            byte* dstRow = dst + y * dstStride;
            byte* srcRow = src + yMap[y] * srcStride;

            for (int x = 0; x < dstWidth; x++)
            {
                dstRow[x] = srcRow[xMap[x]];
            }
        }
    }

    private static int[] BuildNearestMap(int srcSize, int dstSize)
    {
        int[] map = new int[dstSize];
        double scale = (double)srcSize / dstSize;

        for (int i = 0; i < dstSize; i++)
        {
            int srcIndex = (int)((i + 0.5) * scale);
            if (srcIndex >= srcSize)
                srcIndex = srcSize - 1;
            map[i] = srcIndex;
        }

        return map;
    }

    public static ImageDataDto ScaleBicubic(
        ImageDataDto src,
        int dstWidth,
        int dstHeight,
        bool outputManaged = false)
    {
        if (src == null)
            throw new ArgumentNullException(nameof(src));

        ImageDataDtoHelper.Validate(src);

        if (dstWidth <= 0 || dstHeight <= 0)
            throw new ArgumentException("目标宽高必须大于 0");

        if (src.ImageWidth == dstWidth && src.ImageHeight == dstHeight)
            return ImageDataDtoHelper.Clone(src, outputManaged ? MemoryConvertType.ToManaged : MemoryConvertType.ToUnmanaged);

        return src.ImageDepth == 8
            ? ScaleBicubic8(src, dstWidth, dstHeight, outputManaged)
            : ScaleBicubic16(src, dstWidth, dstHeight, outputManaged);
    }

    private static ImageDataDto ScaleBicubic8(
        ImageDataDto src,
        int dstWidth,
        int dstHeight,
        bool outputManaged)
    {
        int srcWidth = src.ImageWidth;
        int srcHeight = src.ImageHeight;
        int channels = src.ImageChannel;
        int srcStride = ImageDataDtoHelper.GetStrideBytesPerRow(src);
        int srcAlphaStride = ImageDataDtoHelper.GetAlphaStrideBytesPerRow(src);

        int dstStride = checked(dstWidth * channels);
        int dstImageBytes = checked(dstStride * dstHeight);
        int dstAlphaBytes = src.HasAnyAlpha ? checked(dstWidth * dstHeight) : 0;

        IntPtr dstImage = IntPtr.Zero;
        IntPtr dstAlpha = IntPtr.Zero;
        byte[]? dstImageManaged = null;
        byte[]? dstAlphaManaged = null;

        if (src.HasUnmanagedImage)
        {
            return ScaleBicubic8FromPointer(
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
            return ScaleBicubic8FromPointer(
                src,
                pImage,
                src.HasManagedAlpha ? pAlpha : null,
                dstWidth,
                dstHeight,
                outputManaged);
        }
    }

    private static ImageDataDto ScaleBicubic8FromPointer(
        ImageDataDto src,
        byte* srcImage,
        byte* srcAlpha,
        int dstWidth,
        int dstHeight,
        bool outputManaged)
    {
        int srcWidth = src.ImageWidth;
        int srcHeight = src.ImageHeight;
        int channels = src.ImageChannel;
        int srcStride = ImageDataDtoHelper.GetStrideBytesPerRow(src);
        int srcAlphaStride = ImageDataDtoHelper.GetAlphaStrideBytesPerRow(src);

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

            return new ImageDataDto
            {
                ImageWidth = dstWidth,
                ImageHeight = dstHeight,
                ImageDepth = 8,
                RealDepth = src.RealDepth,
                Image = dstImage,
                ImageBytes = dstImageManaged,
                Alpha = dstAlpha,
                AlphaBytes = dstAlphaManaged,
                ImageChannel = channels,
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

    private static ImageDataDto ScaleBicubic16(
        ImageDataDto src,
        int dstWidth,
        int dstHeight,
        bool outputManaged)
    {
        if (src.HasUnmanagedImage)
        {
            return ScaleBicubic16FromPointer(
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
            return ScaleBicubic16FromPointer(
                src,
                (ushort*)pImageBytes,
                src.HasManagedAlpha ? pAlpha : null,
                dstWidth,
                dstHeight,
                outputManaged);
        }
    }

    private static ImageDataDto ScaleBicubic16FromPointer(
        ImageDataDto src,
        ushort* srcImage,
        byte* srcAlpha,
        int dstWidth,
        int dstHeight,
        bool outputManaged)
    {
        int srcWidth = src.ImageWidth;
        int srcHeight = src.ImageHeight;
        int channels = src.ImageChannel;
        int srcStrideU16 = ImageDataDtoHelper.GetStrideBytesPerRow(src) / 2;
        int srcAlphaStride = ImageDataDtoHelper.GetAlphaStrideBytesPerRow(src);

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

            return new ImageDataDto
            {
                ImageWidth = dstWidth,
                ImageHeight = dstHeight,
                ImageDepth = 16,
                RealDepth = src.RealDepth,
                Image = dstImage,
                ImageBytes = dstImageManaged,
                Alpha = dstAlpha,
                AlphaBytes = dstAlphaManaged,
                ImageChannel = channels,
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
    #endregion

    #region 辅助

    private static void Validate(ImageDataDto src)
    {
        if (src.Image == IntPtr.Zero)
            throw new ArgumentException("Image 不能为空", nameof(src));

        if (src.ImageWidth <= 0 || src.ImageHeight <= 0)
            throw new ArgumentException("宽高必须大于 0", nameof(src));

        if (src.ImageDepth != 8 && src.ImageDepth != 16)
            throw new NotSupportedException("只支持 8bit / 16bit");
    }



    private static ImageDataDto NewDto(int width, int height, int depth, int realDepth, void* image, void* alpha)
    {
        return new ImageDataDto
        {
            ImageWidth = width,
            ImageHeight = height,
            ImageDepth = depth,
            RealDepth = realDepth,
            Image = (IntPtr)image,
            Alpha = (IntPtr)alpha,
            ImageChannel = 1,
            ImageMemoryMode = ImageMemoryMode.Owned,
            AlphaMemoryMode = ImageMemoryMode.Owned,
            StrideBytesPerRow = 0
        };
    }
    private static int Clamp(int value, int min, int max)
    {
        if (value < min) return min;
        if (value > max) return max;
        return value;
    }

    private static byte ClampToByte(double value)
    {
        int v = (int)Math.Round(value);
        if (v < 0) return 0;
        if (v > 255) return 255;
        return (byte)v;
    }

    private static ushort ClampToUShort(double value)
    {
        int v = (int)Math.Round(value);
        if (v < 0) return 0;
        if (v > 65535) return 65535;
        return (ushort)v;
    }

    /// <summary>
    /// Catmull-Rom cubic kernel, a = -0.5
    /// </summary>
    private static double CubicWeight(double x)
    {
        const double a = -0.5;

        x = Math.Abs(x);
        double x2 = x * x;
        double x3 = x2 * x;

        if (x <= 1.0)
            return (a + 2.0) * x3 - (a + 3.0) * x2 + 1.0;

        if (x < 2.0)
            return a * x3 - 5.0 * a * x2 + 8.0 * a * x - 4.0 * a;

        return 0.0;
    }
    #endregion
}
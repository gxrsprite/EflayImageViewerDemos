using Ruifei.ImageDtoOps;
using System;
using System.Runtime.InteropServices;

public static unsafe partial class ImageDataDtoHelper
{

    /// <summary>
    /// 获取图像每行的字节数（Stride）
    ///
    /// 规则：
    /// 1）优先使用 DTO 中显式设置的 StrideBytesPerRow
    /// 2）若为 0，则自动推导：
    ///     width * channel * (depth / 8)
    ///
    /// 注意：
    /// - 返回值单位为“字节”
    /// - 使用 checked 防止乘法溢出
    /// - 支持 8bit / 16bit，多通道（如 RGB）
    /// </summary>
    public static int GetStrideBytesPerRow(ImageDataDto src)
    {
        if (src == null) throw new ArgumentNullException(nameof(src));

        if (src.StrideBytesPerRow > 0)
            return src.StrideBytesPerRow;

        checked
        {
            return src.ImageWidth * src.ImageChannel * src.ImageDepth / 8;
        }
    }

    /// <summary>
    /// 获取 Alpha 平面的 stride（每行字节数）
    ///
    /// 设计约定：
    /// - Alpha 固定为 8bit 单通道
    /// - 不参与 ImageChannel
    /// - 不允许 padding（默认紧密排列）
    ///
    /// 因此：
    /// stride = width * 1
    ///
    /// 注意：
    /// 如果未来支持：
    /// - Alpha padding
    /// - 多通道 alpha（很少见）
    /// 这里需要扩展
    /// </summary>
    public static int GetAlphaStrideBytesPerRow(ImageDataDto src)
    {
        if (src == null) throw new ArgumentNullException(nameof(src));

        checked
        {
            return src.ImageWidth; // Alpha固定8bit单通道
        }
    }


    /// <summary>
    /// 获取图像数据缓冲区总字节数
    ///
    /// 计算方式：
    ///     stride * height
    ///
    /// 注意：
    /// - stride 已考虑 padding（如果存在）
    /// - 返回值用于：
    ///     - 分配内存
    ///     - 拷贝数据
    ///     - 校验 buffer 长度
    ///
    /// 使用 checked 防止整数溢出
    /// </summary>
    public static int GetImageBufferSize(ImageDataDto src)
    {
        if (src == null) throw new ArgumentNullException(nameof(src));

        checked
        {
            return GetStrideBytesPerRow(src) * src.ImageHeight;
        }
    }

    /// <summary>
    /// 获取 Alpha 数据缓冲区总字节数
    ///
    /// 计算方式：
    ///     alphaStride * height
    ///
    /// 注意：
    /// - Alpha 为独立平面
    /// - 当前固定为 8bit 单通道
    /// </summary>
    public static int GetAlphaBufferSize(ImageDataDto src)
    {
        if (src == null) throw new ArgumentNullException(nameof(src));

        checked
        {
            return GetAlphaStrideBytesPerRow(src) * src.ImageHeight;
        }
    }

    /// <summary>
    /// 校验 ImageDataDto 是否合法可用
    ///
    /// 校验内容：
    ///
    /// 1）基本尺寸合法性
    ///     - Width > 0
    ///     - Height > 0
    ///     - Channel > 0
    ///
    /// 2）位深合法性
    ///     - 仅支持 8bit / 16bit
    ///
    /// 3）数据存在性
    ///     - 至少有一种图像数据来源：
    ///         - 非托管指针（Image）
    ///         - 托管数组（ImageBytes）
    ///
    /// 注意：
    /// - 不校验 stride 是否合理（由调用方或其他 helper 负责）
    /// - 不校验 Alpha 一致性（可扩展）
    ///
    /// 使用场景：
    /// - 所有算法入口必须调用
    /// - 防止空指针 / 越界 / 错误配置
    /// </summary>
    public static void Validate(ImageDataDto src)
    {
        if (src == null) throw new ArgumentNullException(nameof(src));
        if (src.ImageWidth <= 0) throw new ArgumentOutOfRangeException(nameof(src.ImageWidth));
        if (src.ImageHeight <= 0) throw new ArgumentOutOfRangeException(nameof(src.ImageHeight));
        if (src.ImageChannel <= 0) throw new ArgumentOutOfRangeException(nameof(src.ImageChannel));
        if (src.ImageDepth != 8 && src.ImageDepth != 16)
            throw new NotSupportedException("Only ImageDepth 8/16 is supported.");

        bool hasImage = src.Image != IntPtr.Zero || (src.ImageBytes != null && src.ImageBytes.Length > 0);
        if (!hasImage)
            throw new InvalidOperationException("ImageDataDto has no image data.");
    }

    /// <summary>
    /// 将任意来源（托管 / 非托管）的图像数据复制为“托管版本”
    ///
    /// 行为：
    /// - Image → byte[]
    /// - Alpha → byte[]
    /// - 返回新的 DTO（深拷贝）
    ///
    /// 内存策略：
    /// - 输出使用托管数组（GC 管理）
    /// - 不再依赖原始内存
    ///
    /// 使用场景：
    /// - UI 层使用
    /// - Debug / 序列化
    /// - 防止非托管内存泄漏
    ///
    /// 注意：
    /// - 始终做“完整拷贝”（非零拷贝）
    /// - stride 保持一致
    /// </summary>
    public static ImageDataDto ToManagedCopy(ImageDataDto src)
    {
        Validate(src);

        int imageBytes = GetImageBufferSize(src);
        int alphaBytes = src.HasAnyAlpha ? GetAlphaBufferSize(src) : 0;

        byte[] managedImage = new byte[imageBytes];
        byte[]? managedAlpha = alphaBytes > 0 ? new byte[alphaBytes] : null;

        if (src.HasUnmanagedImage)
        {
            Marshal.Copy(src.Image, managedImage, 0, imageBytes);
        }
        else
        {
            Buffer.BlockCopy(src.ImageBytes!, 0, managedImage, 0, imageBytes);
        }

        if (managedAlpha != null)
        {
            if (src.HasUnmanagedAlpha)
            {
                Marshal.Copy(src.Alpha, managedAlpha, 0, alphaBytes);
            }
            else
            {
                Buffer.BlockCopy(src.AlphaBytes!, 0, managedAlpha, 0, alphaBytes);
            }
        }

        return new ImageDataDto
        {
            ImageWidth = src.ImageWidth,
            ImageHeight = src.ImageHeight,
            ImageDepth = src.ImageDepth,
            RealDepth = src.RealDepth,
            Image = IntPtr.Zero,
            ImageBytes = managedImage,
            Alpha = IntPtr.Zero,
            AlphaBytes = managedAlpha,
            ImageChannel = src.ImageChannel,
            StrideBytesPerRow = GetStrideBytesPerRow(src),
            ImageMemoryMode = ImageMemoryMode.Managed,
            AlphaMemoryMode = managedAlpha != null ? ImageMemoryMode.Managed : ImageMemoryMode.None
        };
    }

    /// <summary>
    /// 将图像复制为“非托管内存版本”
    ///
    /// 行为：
    /// - 分配 NativeMemory
    /// - 拷贝 Image / Alpha 数据
    /// - 返回新的 DTO（深拷贝）
    ///
    /// 内存策略：
    /// - 使用 NativeMemory.Alloc
    /// - 调用方必须 Dispose（否则泄漏）
    ///
    /// 使用场景：
    /// - 高性能算法
    /// - 与 C/C++ / SIMD / GPU 交互
    ///
    /// 异常安全：
    /// - 分配失败或拷贝异常时自动释放已分配内存
    ///
    /// 注意：
    /// - 返回 DTO 的 ImageMemoryMode = Owned
    /// - 必须调用 Dispose() 释放
    /// </summary>
    public static ImageDataDto ToUnmanagedCopy(ImageDataDto src)
    {
        Validate(src);

        int imageBytes = GetImageBufferSize(src);
        int alphaBytes = src.HasAnyAlpha ? GetAlphaBufferSize(src) : 0;

        IntPtr unmanagedImage = IntPtr.Zero;
        IntPtr unmanagedAlpha = IntPtr.Zero;

        try
        {
            unmanagedImage = (IntPtr)NativeMemory.Alloc((nuint)imageBytes);

            if (src.HasUnmanagedImage)
            {
                Buffer.MemoryCopy(src.Image.ToPointer(), unmanagedImage.ToPointer(), imageBytes, imageBytes);
            }
            else
            {
                fixed (byte* pSrc = src.ImageBytes!)
                {
                    Buffer.MemoryCopy(pSrc, unmanagedImage.ToPointer(), imageBytes, imageBytes);
                }
            }

            if (alphaBytes > 0)
            {
                unmanagedAlpha = (IntPtr)NativeMemory.Alloc((nuint)alphaBytes);

                if (src.HasUnmanagedAlpha)
                {
                    Buffer.MemoryCopy(src.Alpha.ToPointer(), unmanagedAlpha.ToPointer(), alphaBytes, alphaBytes);
                }
                else
                {
                    fixed (byte* pAlpha = src.AlphaBytes!)
                    {
                        Buffer.MemoryCopy(pAlpha, unmanagedAlpha.ToPointer(), alphaBytes, alphaBytes);
                    }
                }
            }

            return new ImageDataDto
            {
                ImageWidth = src.ImageWidth,
                ImageHeight = src.ImageHeight,
                ImageDepth = src.ImageDepth,
                RealDepth = src.RealDepth,
                Image = unmanagedImage,
                ImageBytes = null,
                Alpha = unmanagedAlpha,
                AlphaBytes = null,
                ImageChannel = src.ImageChannel,
                StrideBytesPerRow = GetStrideBytesPerRow(src),
                ImageMemoryMode = ImageMemoryMode.Owned,
                AlphaMemoryMode = unmanagedAlpha != IntPtr.Zero ? ImageMemoryMode.Owned : ImageMemoryMode.None
            };
        }
        catch
        {
            if (unmanagedImage != IntPtr.Zero)
                NativeMemory.Free(unmanagedImage.ToPointer());

            if (unmanagedAlpha != IntPtr.Zero)
                NativeMemory.Free(unmanagedAlpha.ToPointer());

            throw;
        }
    }

    /// <summary>
    /// 克隆图像数据（深拷贝）
    ///
    /// 参数：
    /// - convertType = MemoryConvertType.AsSame -> 复制为与原图相同内存类型
    /// - convertType = MemoryConvertType.ToManaged -> 返回托管版本（byte[]）
    /// - convertType = MemoryConvertType.ToUnmanaged -> 返回非托管版本（NativeMemory）
    ///
    /// 本质：
    /// - 封装 ToManagedCopy / ToUnmanagedCopy
    ///
    /// 使用场景：
    /// - 在不修改原图的情况下做处理
    /// - 控制内存类型（性能 vs 安全）
    /// </summary>
    public static ImageDataDto Clone(ImageDataDto src, MemoryConvertType convertType = MemoryConvertType.AsSame)
    {
        switch (convertType)
        {
            case MemoryConvertType.AsSame:
                if (src.ImageMemoryMode == ImageMemoryMode.Managed)
                    return ToManagedCopy(src);
                else
                    return ToUnmanagedCopy(src);

            case MemoryConvertType.ToManaged:
                return ToManagedCopy(src);

            case MemoryConvertType.ToUnmanaged:
                return ToUnmanagedCopy(src);

            default:
                throw new ArgumentOutOfRangeException(nameof(convertType));
        }
    }

    /// <summary>
    /// 兼容旧接口：按布尔参数指定输出托管/非托管
    /// </summary>
    public static ImageDataDto Clone(ImageDataDto src, bool toManaged)
    {
        return Clone(src, toManaged ? MemoryConvertType.ToManaged : MemoryConvertType.ToUnmanaged);
    }

    /// <summary>
    /// 创建一个与源图尺寸/通道/位深一致的输出 DTO，根据转换类型决定内存模式。
    /// 
    /// Alpha 始终拷贝，如果有的话。
    /// </summary>
    public static ImageDataDto CreateOutputLike(ImageDataDto src, MemoryConvertType convertType = MemoryConvertType.AsSame)
    {
        switch (convertType)
        {
            case MemoryConvertType.AsSame:
                if (src.ImageMemoryMode == ImageMemoryMode.Managed)
                    return ToManagedCopy(src);
                else
                    return ToUnmanagedCopy(src);
            case MemoryConvertType.ToManaged:
                return ToManagedCopy(src);
            case MemoryConvertType.ToUnmanaged:
                return ToUnmanagedCopy(src);
            default:
                throw new ArgumentOutOfRangeException(nameof(convertType));
        }
    }


    /// <summary>
    /// 释放 ImageDataDto 持有的非托管内存
    /// </summary>
    public static void Free(ImageDataDto? image)
    {
        if (image == null)
            return;

        if (image.Image != IntPtr.Zero)
        {
            NativeMemory.Free(image.Image.ToPointer());
            image.Image = IntPtr.Zero;
        }

        if (image.Alpha != IntPtr.Zero)
        {
            NativeMemory.Free(image.Alpha.ToPointer());
            image.Alpha = IntPtr.Zero;
        }
    }

    /// <summary>
    /// 对 CropRegionWithPaddingAlpha 的返回结果做 DTO 封装
    /// 支持输入 8bit / 16bit，输出深度与输入一致
    /// </summary>
    public static ImageDataDto CropRegionWithPaddingAlphaToDto(
        void* source,
        int imageWidth,
        int imageHeight,
        int centerX,
        int centerY,
        int cropWidth,
        int cropHeight,
        int pixelSize,
        int strideBytesPerRow,
        int? realDepth = null)
    {
        if (source == null)
            throw new ArgumentNullException(nameof(source));

        if (imageWidth <= 0 || imageHeight <= 0)
            throw new ArgumentException("原图宽高必须大于 0");

        if (cropWidth <= 0 || cropHeight <= 0)
            throw new ArgumentException("裁剪宽高必须大于 0");

        if (pixelSize != 1 && pixelSize != 2)
            throw new NotSupportedException("pixelSize 目前只支持 1(8bit) 或 2(16bit)");

        CropResult crop = GrayscaleCropperFlexible.CropRegionWithPaddingAlpha(
            source,
            imageWidth,
            imageHeight,
            centerX,
            centerY,
            cropWidth,
            cropHeight,
            pixelSize,
            strideBytesPerRow);

        if (crop.Image == null)
            throw new InvalidOperationException("CropRegionWithPaddingAlpha 返回的 Image 为空");

        int imageDepth = pixelSize == 1 ? 8 : 16;

        return new ImageDataDto
        {
            ImageWidth = cropWidth,
            ImageHeight = cropHeight,
            ImageDepth = imageDepth,
            RealDepth = realDepth ?? imageDepth,
            Image = (IntPtr)crop.Image,
            Alpha = (IntPtr)crop.Alpha,
            ImageChannel = 1,
            ImageMemoryMode = ImageMemoryMode.Owned,
            AlphaMemoryMode = ImageMemoryMode.Owned,
            StrideBytesPerRow = 0
        };
    }

    /// <summary>
    /// 对 CropRegionWithPaddingAlpha16To8 的返回结果做 DTO 封装
    /// 输入 16bit，输出固定 8bit
    /// </summary>
    public static ImageDataDto CropRegionWithPaddingAlpha16To8ToDto(
        void* source,
        int imageWidth,
        int imageHeight,
        int centerX,
        int centerY,
        int cropWidth,
        int cropHeight,
        int strideBytesPerRow,
        int shift,
        int realDepth = 16)
    {
        if (source == null)
            throw new ArgumentNullException(nameof(source));

        if (imageWidth <= 0 || imageHeight <= 0)
            throw new ArgumentException("原图宽高必须大于 0");

        if (cropWidth <= 0 || cropHeight <= 0)
            throw new ArgumentException("裁剪宽高必须大于 0");

        CropResult crop = GrayscaleCropperFlexible.CropRegionWithPaddingAlpha16To8(
            source,
            imageWidth,
            imageHeight,
            centerX,
            centerY,
            cropWidth,
            cropHeight,
            strideBytesPerRow,
            shift);

        if (crop.Image == null)
            throw new InvalidOperationException("CropRegionWithPaddingAlpha16To8 返回的 Image 为空");

        return new ImageDataDto
        {
            ImageWidth = cropWidth,
            ImageHeight = cropHeight,
            ImageDepth = 8,
            RealDepth = realDepth,
            Image = (IntPtr)crop.Image,
            Alpha = (IntPtr)crop.Alpha,
            ImageChannel = 1,
            ImageMemoryMode = ImageMemoryMode.Owned,
            AlphaMemoryMode = ImageMemoryMode.Owned,
            StrideBytesPerRow = 0
        };
    }

    #region 位深转换

    /// <summary>
    /// 将 16bit 图像转换为 8bit 图像。
    ///
    /// 转换规则：
    /// - 优先根据 RealDepth 自动计算有效位数
    /// - 当 RealDepth > 8 时，按右移 (RealDepth - 8) 位降到 8bit
    /// - 当 RealDepth <= 8 时，不右移，直接截断到 0~255
    ///
    /// 示例：
    /// - RealDepth = 10 => dst = src >> 2
    /// - RealDepth = 12 => dst = src >> 4
    /// - RealDepth = 14 => dst = src >> 6
    /// - RealDepth = 16 => dst = src >> 8
    ///
    /// 注意：
    /// - 这里只做“位深压缩”，不是 min/max 归一化
    /// - 若要按统计范围拉伸，请使用 Normalize 类算子
    /// - 输出默认返回托管 DTO
    /// </summary>
    public static ImageDataDto Convert16To8(
    ImageDataDto src,
    MemoryConvertType convertType = MemoryConvertType.AsSame)
    {
        Validate(src);

        if (src.ImageDepth != 16)
            throw new NotSupportedException("Convert16To8 only supports ImageDepth == 16.");

        // 1️⃣ 创建输出（按策略）
        ImageDataDto dst = CreateOutputForConvert16To8(src, convertType);

        try
        {
            // 2️⃣ 修改输出属性
            dst.ImageDepth = 8;
            dst.RealDepth = Math.Min(src.RealDepth, 8);

            dst.StrideBytesPerRow = checked(src.ImageWidth * src.ImageChannel);

            // 3️⃣ 执行转换
            Convert16To8Core(src, dst);

            return dst;
        }
        catch
        {
            dst.Dispose();
            throw;
        }
    }

    /// <summary>
    /// 16bit -> 8bit 核心转换。
    /// 支持以下四种内存模式组合：
    /// 1. 托管 -> 托管
    /// 2. 托管 -> 非托管
    /// 3. 非托管 -> 托管
    /// 4. 非托管 -> 非托管
    /// </summary>
    private static unsafe void Convert16To8Core(ImageDataDto src, ImageDataDto dst)
    {
        int width = src.ImageWidth;
        int height = src.ImageHeight;
        int channels = src.ImageChannel;

        int srcStrideBytes = ImageDataDtoHelper.GetStrideBytesPerRow(src);
        int dstStrideBytes = ImageDataDtoHelper.GetStrideBytesPerRow(dst);

        int scalarCountPerRow = checked(width * channels);

        int realDepth = src.RealDepth;
        if (realDepth <= 0 || realDepth > 16)
            realDepth = 16;

        int shift = Math.Max(0, realDepth - 8);

        bool srcManaged = src.ImageMemoryMode == ImageMemoryMode.Managed;
        bool dstManaged = dst.ImageMemoryMode == ImageMemoryMode.Managed;

        if (srcManaged && dstManaged)
        {
            fixed (byte* pSrcBytes = src.ImageBytes!)
            fixed (byte* pDstBytes = dst.ImageBytes!)
            {
                Convert16To8Impl(
                    (ushort*)pSrcBytes, srcStrideBytes,
                    pDstBytes, dstStrideBytes,
                    scalarCountPerRow, height, shift);
            }
        }
        else if (srcManaged && !dstManaged)
        {
            fixed (byte* pSrcBytes = src.ImageBytes!)
            {
                byte* pDst = (byte*)dst.Image.ToPointer();

                Convert16To8Impl(
                    (ushort*)pSrcBytes, srcStrideBytes,
                    pDst, dstStrideBytes,
                    scalarCountPerRow, height, shift);
            }
        }
        else if (!srcManaged && dstManaged)
        {
            ushort* pSrc = (ushort*)src.Image.ToPointer();

            fixed (byte* pDstBytes = dst.ImageBytes!)
            {
                Convert16To8Impl(
                    pSrc, srcStrideBytes,
                    pDstBytes, dstStrideBytes,
                    scalarCountPerRow, height, shift);
            }
        }
        else
        {
            ushort* pSrc = (ushort*)src.Image.ToPointer();
            byte* pDst = (byte*)dst.Image.ToPointer();

            Convert16To8Impl(
                pSrc, srcStrideBytes,
                pDst, dstStrideBytes,
                scalarCountPerRow, height, shift);
        }
    }

    /// <summary>
    /// 16bit -> 8bit 实际实现。
    /// 
    /// 输入按 ushort 读取，输出按 byte 写入。
    /// - 当 shift > 0 时执行右移压缩
    /// - 当 shift == 0 时直接截断到 byte
    /// </summary>
    private static unsafe void Convert16To8Impl(
        ushort* src, int srcStrideBytes,
        byte* dst, int dstStrideBytes,
        int scalarCountPerRow,
        int height,
        int shift)
    {
        int srcStride = srcStrideBytes / sizeof(ushort);

        for (int y = 0; y < height; y++)
        {
            ushort* s = src + y * srcStride;
            byte* d = dst + y * dstStrideBytes;

            for (int i = 0; i < scalarCountPerRow; i++)
            {
                ushort v = s[i];

                if (shift > 0)
                {
                    v = (ushort)(v >> shift);
                }

                d[i] = v > 255 ? (byte)255 : (byte)v;
            }

            // dst 已经是紧密 8bit 输出，理论上没有 padding
            // 但保留通用处理更稳
            ZeroPadding(d, scalarCountPerRow, dstStrideBytes);
        }
    }


    /// <summary>
    /// 将 16bit 图像的有效位深转换到指定目标位深，返回新的 DTO。
    ///
    /// 规则：
    /// - ImageDepth 保持 16
    /// - RealDepth 改为 targetRealDepth
    /// - 数据值按右移方式压缩到目标有效位深范围
    ///
    /// 例如：
    /// - RealDepth=16 -> target=12  => 右移 4 位
    /// - RealDepth=14 -> target=10  => 右移 4 位
    /// - RealDepth=12 -> target=10  => 右移 2 位
    ///
    /// 注意：
    /// - 这里只做“位深压缩”，不是 min/max 归一化
    /// - 默认 outputManaged = false，即输出非托管内存
    /// </summary>
    public static ImageDataDto Convert16ToRealDepth(
        ImageDataDto src,
        int targetRealDepth,
        bool outputManaged = false)
    {
        ImageDataDtoHelper.Validate(src);

        if (src.ImageDepth != 16)
            throw new NotSupportedException("Convert16ToRealDepth only supports ImageDepth == 16.");

        ValidateTargetRealDepth(targetRealDepth);

        ImageDataDto dst = CreateOutputLike(src, outputManaged);

        try
        {
            dst.ImageDepth = 16;
            dst.RealDepth = targetRealDepth;

            Convert16ToRealDepthCore(src, dst, targetRealDepth);
            return dst;
        }
        catch
        {
            dst.Dispose();
            throw;
        }
    }

    /// <summary>
    /// 原地将 16bit 图像的有效位深转换到指定目标位深。
    ///
    /// 说明：
    /// - 因为存储仍是 16bit，所以允许原地修改
    /// - RealDepth 会被更新为 targetRealDepth
    /// </summary>
    public static void Convert16ToRealDepthInplace(ImageDataDto src, int targetRealDepth)
    {
        ImageDataDtoHelper.Validate(src);

        if (src.ImageDepth != 16)
            throw new NotSupportedException("Convert16ToRealDepthInplace only supports ImageDepth == 16.");

        ValidateTargetRealDepth(targetRealDepth);

        Convert16ToRealDepthCore(src, src, targetRealDepth);
        src.RealDepth = targetRealDepth;
    }

    /// <summary>
    /// 实际核心实现。
    ///
    /// 压缩策略：
    /// - 若源有效位深 > 目标位深，则右移压缩
    /// - 若源有效位深 == 目标位深，则直接拷贝
    /// - 若源有效位深 < 目标位深，则左移扩展后再裁剪到目标位深范围
    ///
    /// 若你不想支持升位深，可以把 delta &lt; 0 分支改成直接抛异常。
    /// </summary>
    private static unsafe void Convert16ToRealDepthCore(
        ImageDataDto src,
        ImageDataDto dst,
        int targetRealDepth)
    {
        int scalarCountPerRow = checked(src.ImageWidth * src.ImageChannel);
        int srcStrideBytes = ImageDataDtoHelper.GetStrideBytesPerRow(src);
        int dstStrideBytes = ImageDataDtoHelper.GetStrideBytesPerRow(dst);
        int height = src.ImageHeight;

        int srcRealDepth = NormalizeSourceRealDepth(src.RealDepth);

        if (src.ImageMemoryMode == ImageMemoryMode.Managed &&
            dst.ImageMemoryMode == ImageMemoryMode.Managed)
        {
            fixed (byte* pSrcBytes = src.ImageBytes!)
            fixed (byte* pDstBytes = dst.ImageBytes!)
            {
                Convert16ToRealDepthImpl(
                    (ushort*)pSrcBytes, srcStrideBytes,
                    (ushort*)pDstBytes, dstStrideBytes,
                    scalarCountPerRow, height,
                    srcRealDepth, targetRealDepth);
            }
        }
        else if (src.ImageMemoryMode == ImageMemoryMode.Managed)
        {
            fixed (byte* pSrcBytes = src.ImageBytes!)
            {
                ushort* pDst = (ushort*)dst.Image.ToPointer();

                Convert16ToRealDepthImpl(
                    (ushort*)pSrcBytes, srcStrideBytes,
                    pDst, dstStrideBytes,
                    scalarCountPerRow, height,
                    srcRealDepth, targetRealDepth);
            }
        }
        else if (dst.ImageMemoryMode == ImageMemoryMode.Managed)
        {
            ushort* pSrc = (ushort*)src.Image.ToPointer();

            fixed (byte* pDstBytes = dst.ImageBytes!)
            {
                Convert16ToRealDepthImpl(
                    pSrc, srcStrideBytes,
                    (ushort*)pDstBytes, dstStrideBytes,
                    scalarCountPerRow, height,
                    srcRealDepth, targetRealDepth);
            }
        }
        else
        {
            ushort* pSrc = (ushort*)src.Image.ToPointer();
            ushort* pDst = (ushort*)dst.Image.ToPointer();

            Convert16ToRealDepthImpl(
                pSrc, srcStrideBytes,
                pDst, dstStrideBytes,
                scalarCountPerRow, height,
                srcRealDepth, targetRealDepth);
        }
    }

    /// <summary>
    /// 16bit 容器下的有效位深转换实现。
    ///
    /// 数据始终以 ushort 存储。
    /// </summary>
    private static unsafe void Convert16ToRealDepthImpl(
        ushort* src, int srcStrideBytes,
        ushort* dst, int dstStrideBytes,
        int scalarCountPerRow,
        int height,
        int srcRealDepth,
        int targetRealDepth)
    {
        int srcStride = srcStrideBytes / sizeof(ushort);
        int dstStride = dstStrideBytes / sizeof(ushort);

        int delta = srcRealDepth - targetRealDepth;
        uint targetMask = targetRealDepth == 16
            ? 0xFFFFu
            : ((1u << targetRealDepth) - 1u);

        for (int y = 0; y < height; y++)
        {
            ushort* s = src + y * srcStride;
            ushort* d = dst + y * dstStride;

            for (int i = 0; i < scalarCountPerRow; i++)
            {
                uint v = s[i];
                uint result;

                if (delta > 0)
                {
                    // 降有效位深：右移压缩
                    result = v >> delta;
                }
                else if (delta < 0)
                {
                    // 升有效位深：左移扩展
                    result = v << (-delta);
                }
                else
                {
                    result = v;
                }

                result &= targetMask;
                d[i] = (ushort)result;
            }

            int rowValidBytes = scalarCountPerRow * sizeof(ushort);
            ZeroPadding((byte*)d, rowValidBytes, dstStrideBytes);
        }
    }

    /// <summary>
    /// 创建一个与源图同尺寸/同通道/同 stride 的输出 DTO。
    /// 输出位深仍为 16bit。
    /// </summary>
    private static unsafe ImageDataDto CreateOutputLike(ImageDataDto src, bool outputManaged)
    {
        int imageBytes = ImageDataDtoHelper.GetImageBufferSize(src);
        int alphaBytes = HasAnyAlpha(src)
            ? ImageDataDtoHelper.GetAlphaBufferSize(src)
            : 0;

        if (outputManaged)
        {
            byte[] managedImage = new byte[imageBytes];
            byte[]? managedAlpha = alphaBytes > 0
                ? CopyAlphaToManaged(src)
                : null;

            return new ImageDataDto
            {
                ImageWidth = src.ImageWidth,
                ImageHeight = src.ImageHeight,
                ImageDepth = 16,
                RealDepth = src.RealDepth,
                Image = IntPtr.Zero,
                ImageBytes = managedImage,
                Alpha = IntPtr.Zero,
                AlphaBytes = managedAlpha,
                ImageChannel = src.ImageChannel,
                StrideBytesPerRow = ImageDataDtoHelper.GetStrideBytesPerRow(src),
                ImageMemoryMode = ImageMemoryMode.Managed,
                AlphaMemoryMode = managedAlpha != null ? ImageMemoryMode.Managed : ImageMemoryMode.None
            };
        }
        else
        {
            IntPtr imagePtr = IntPtr.Zero;
            IntPtr alphaPtr = IntPtr.Zero;

            try
            {
                imagePtr = (IntPtr)NativeMemory.Alloc((nuint)imageBytes);

                if (alphaBytes > 0)
                {
                    alphaPtr = (IntPtr)NativeMemory.Alloc((nuint)alphaBytes);

                    if (src.AlphaMemoryMode == ImageMemoryMode.Managed)
                    {
                        fixed (byte* pAlpha = src.AlphaBytes!)
                        {
                            Buffer.MemoryCopy(pAlpha, alphaPtr.ToPointer(), alphaBytes, alphaBytes);
                        }
                    }
                    else
                    {
                        Buffer.MemoryCopy(src.Alpha.ToPointer(), alphaPtr.ToPointer(), alphaBytes, alphaBytes);
                    }
                }

                return new ImageDataDto
                {
                    ImageWidth = src.ImageWidth,
                    ImageHeight = src.ImageHeight,
                    ImageDepth = 16,
                    RealDepth = src.RealDepth,
                    Image = imagePtr,
                    ImageBytes = null,
                    Alpha = alphaPtr,
                    AlphaBytes = null,
                    ImageChannel = src.ImageChannel,
                    StrideBytesPerRow = ImageDataDtoHelper.GetStrideBytesPerRow(src),
                    ImageMemoryMode = ImageMemoryMode.Owned,
                    AlphaMemoryMode = alphaPtr != IntPtr.Zero ? ImageMemoryMode.Owned : ImageMemoryMode.None
                };
            }
            catch
            {
                if (imagePtr != IntPtr.Zero)
                    NativeMemory.Free(imagePtr.ToPointer());

                if (alphaPtr != IntPtr.Zero)
                    NativeMemory.Free(alphaPtr.ToPointer());

                throw;
            }
        }
    }

    private static ImageDataDto CreateOutputForConvert16To8(
    ImageDataDto src,
    MemoryConvertType convertType)
    {
        bool toManaged;

        switch (convertType)
        {
            case MemoryConvertType.AsSame:
                toManaged = src.ImageMemoryMode == ImageMemoryMode.Managed;
                break;

            case MemoryConvertType.ToManaged:
                toManaged = true;
                break;

            case MemoryConvertType.ToUnmanaged:
                toManaged = false;
                break;

            default:
                throw new ArgumentOutOfRangeException(nameof(convertType));
        }

        int width = src.ImageWidth;
        int height = src.ImageHeight;
        int channels = src.ImageChannel;

        int stride = checked(width * channels); // 8bit
        int size = checked(stride * height);

        int alphaBytes = HasAnyAlpha(src) ? GetAlphaBufferSize(src) : 0;

        if (toManaged)
        {
            byte[] image = new byte[size];
            byte[]? alpha = alphaBytes > 0 ? CopyAlphaToManaged(src) : null;

            return new ImageDataDto
            {
                ImageWidth = width,
                ImageHeight = height,
                ImageDepth = 8,
                RealDepth = Math.Min(src.RealDepth, 8),

                Image = IntPtr.Zero,
                ImageBytes = image,

                Alpha = IntPtr.Zero,
                AlphaBytes = alpha,

                ImageChannel = channels,
                StrideBytesPerRow = stride,

                ImageMemoryMode = ImageMemoryMode.Managed,
                AlphaMemoryMode = alpha != null ? ImageMemoryMode.Managed : ImageMemoryMode.None
            };
        }
        else
        {
            IntPtr imgPtr = IntPtr.Zero;
            IntPtr alphaPtr = IntPtr.Zero;

            try
            {
                imgPtr = (IntPtr)NativeMemory.Alloc((nuint)size);

                if (alphaBytes > 0)
                {
                    alphaPtr = (IntPtr)NativeMemory.Alloc((nuint)alphaBytes);

                    if (src.HasUnmanagedAlpha)
                    {
                        Buffer.MemoryCopy(
                            src.Alpha.ToPointer(),
                            alphaPtr.ToPointer(),
                            alphaBytes,
                            alphaBytes);
                    }
                    else
                    {
                        fixed (byte* pAlpha = src.AlphaBytes!)
                        {
                            Buffer.MemoryCopy(
                                pAlpha,
                                alphaPtr.ToPointer(),
                                alphaBytes,
                                alphaBytes);
                        }
                    }
                }

                return new ImageDataDto
                {
                    ImageWidth = width,
                    ImageHeight = height,
                    ImageDepth = 8,
                    RealDepth = Math.Min(src.RealDepth, 8),

                    Image = imgPtr,
                    ImageBytes = null,

                    Alpha = alphaPtr,
                    AlphaBytes = null,

                    ImageChannel = channels,
                    StrideBytesPerRow = stride,

                    ImageMemoryMode = ImageMemoryMode.Owned,
                    AlphaMemoryMode = alphaPtr != IntPtr.Zero ? ImageMemoryMode.Owned : ImageMemoryMode.None
                };
            }
            catch
            {
                if (imgPtr != IntPtr.Zero)
                    NativeMemory.Free(imgPtr.ToPointer());

                if (alphaPtr != IntPtr.Zero)
                    NativeMemory.Free(alphaPtr.ToPointer());

                throw;
            }
        }
    }

    /// <summary>
    /// 校验目标有效位深。
    /// 如只想支持 8/10/12/14/16，可改成白名单校验。
    /// </summary>
    private static void ValidateTargetRealDepth(int targetRealDepth)
    {
        if (targetRealDepth < 1 || targetRealDepth > 16)
            throw new ArgumentOutOfRangeException(nameof(targetRealDepth), "targetRealDepth must be between 1 and 16.");
    }

    /// <summary>
    /// 规范化源 RealDepth。若非法则默认按 16 处理。
    /// </summary>
    private static int NormalizeSourceRealDepth(int srcRealDepth)
    {
        if (srcRealDepth < 1 || srcRealDepth > 16)
            return 16;

        return srcRealDepth;
    }

    /// <summary>
    /// 把一行 padding 区域清零。
    /// 这样可避免输出图中 padding 区域残留未初始化数据。
    /// </summary>
    public static unsafe void ZeroPadding(byte* rowPtr, int validBytes, int strideBytes)
    {
        int padding = strideBytes - validBytes;
        if (padding <= 0) return;

        byte* p = rowPtr + validBytes;
        for (int i = 0; i < padding; i++)
        {
            p[i] = 0;
        }
    }

    /// <summary>
    /// 判断图像是否带 Alpha 平面。
    /// Alpha 固定视为独立 8bit 单通道平面。
    /// </summary>
    public static bool HasAnyAlpha(ImageDataDto src)
    {
        if (src == null) throw new ArgumentNullException(nameof(src));

        return src.Alpha != IntPtr.Zero ||
               (src.AlphaBytes != null && src.AlphaBytes.Length > 0);
    }

    /// <summary>
    /// 把源图 Alpha 平面拷贝成托管数组。
    /// 若源图没有 Alpha，则返回 null。
    /// </summary>
    public static byte[]? CopyAlphaToManaged(ImageDataDto src)
    {
        if (!HasAnyAlpha(src))
            return null;

        int alphaBytes = ImageDataDtoHelper.GetAlphaBufferSize(src);
        byte[] managedAlpha = new byte[alphaBytes];

        if (src.Alpha != IntPtr.Zero)
        {
            Marshal.Copy(src.Alpha, managedAlpha, 0, alphaBytes);
        }
        else
        {
            Buffer.BlockCopy(src.AlphaBytes!, 0, managedAlpha, 0, alphaBytes);
        }

        return managedAlpha;
    }

    /// <summary>
    /// 创建一个与源图尺寸/通道/位深一致的托管输出 DTO。
    /// 
    /// 设计选择：
    /// - 非 Inplace 算子默认返回托管输出，便于调试、序列化和避免额外释放负担
    /// - 如果后续你想改成“跟随输入内存模式”，只需要改这一处
    /// 
    /// Alpha：
    /// - 若源图带 Alpha，则拷贝一份托管 Alpha 到输出
    /// - 图像算子默认不改 Alpha，只透传它
    /// </summary>
    public static ImageDataDto CreateManagedOutputLike(ImageDataDto src, bool copyAlpha = true)
    {
        ImageDataDtoHelper.Validate(src);

        int imageBytes = ImageDataDtoHelper.GetImageBufferSize(src);
        byte[] managedImage = new byte[imageBytes];

        byte[]? managedAlpha = null;
        if (copyAlpha && HasAnyAlpha(src))
        {
            managedAlpha = CopyAlphaToManaged(src);
        }

        return new ImageDataDto
        {
            ImageWidth = src.ImageWidth,
            ImageHeight = src.ImageHeight,
            ImageDepth = src.ImageDepth,
            RealDepth = src.RealDepth,
            Image = IntPtr.Zero,
            ImageBytes = managedImage,
            Alpha = IntPtr.Zero,
            AlphaBytes = managedAlpha,
            ImageChannel = src.ImageChannel,
            StrideBytesPerRow = ImageDataDtoHelper.GetStrideBytesPerRow(src),
            ImageMemoryMode = ImageMemoryMode.Managed,
            AlphaMemoryMode = managedAlpha != null ? ImageMemoryMode.Managed : ImageMemoryMode.None
        };
    }

    /// <summary>
    /// 8bit → 高位深（10/12/14/16）扩展。
    ///
    /// 特点：
    /// - 输出仍为 16bit 容器（ushort）
    /// - 通过左移扩展位深
    /// - RealDepth 更新为目标位深
    /// - 支持托管 / 非托管
    /// </summary>
    public static class ImageDataDtoBitDepthExpand
    {
        public static ImageDataDto Expand8ToRealDepth(
            ImageDataDto src,
            int targetRealDepth,
            bool outputManaged = false)
        {
            ImageDataDtoHelper.Validate(src);

            if (src.ImageDepth != 8)
                throw new NotSupportedException("Only supports 8bit input.");

            ValidateTargetRealDepth(targetRealDepth);

            var dst = CreateOutputLike(src, outputManaged);

            try
            {
                dst.ImageDepth = 16;
                dst.RealDepth = targetRealDepth;

                ExpandCore(src, dst, targetRealDepth);
                return dst;
            }
            catch
            {
                dst.Dispose();
                throw;
            }
        }

        private static unsafe void ExpandCore(
            ImageDataDto src,
            ImageDataDto dst,
            int targetRealDepth)
        {
            int scalarCount = checked(src.ImageWidth * src.ImageChannel);
            int srcStride = ImageDataDtoHelper.GetStrideBytesPerRow(src);
            int dstStride = ImageDataDtoHelper.GetStrideBytesPerRow(dst);
            int height = src.ImageHeight;

            int shift = targetRealDepth - 8;

            if (src.ImageMemoryMode == ImageMemoryMode.Managed &&
                dst.ImageMemoryMode == ImageMemoryMode.Managed)
            {
                fixed (byte* pSrc = src.ImageBytes!)
                fixed (byte* pDstBytes = dst.ImageBytes!)
                {
                    ExpandImpl(
                        pSrc, srcStride,
                        (ushort*)pDstBytes, dstStride,
                        scalarCount, height, shift);
                }
            }
            else if (src.ImageMemoryMode == ImageMemoryMode.Managed)
            {
                fixed (byte* pSrc = src.ImageBytes!)
                {
                    ushort* pDst = (ushort*)dst.Image.ToPointer();

                    ExpandImpl(
                        pSrc, srcStride,
                        pDst, dstStride,
                        scalarCount, height, shift);
                }
            }
            else if (dst.ImageMemoryMode == ImageMemoryMode.Managed)
            {
                byte* pSrc = (byte*)src.Image.ToPointer();

                fixed (byte* pDstBytes = dst.ImageBytes!)
                {
                    ExpandImpl(
                        pSrc, srcStride,
                        (ushort*)pDstBytes, dstStride,
                        scalarCount, height, shift);
                }
            }
            else
            {
                byte* pSrc = (byte*)src.Image.ToPointer();
                ushort* pDst = (ushort*)dst.Image.ToPointer();

                ExpandImpl(
                    pSrc, srcStride,
                    pDst, dstStride,
                    scalarCount, height, shift);
            }
        }

        private static unsafe void ExpandImpl(
            byte* src, int srcStride,
            ushort* dst, int dstStrideBytes,
            int countPerRow,
            int height,
            int shift)
        {
            int dstStride = dstStrideBytes / sizeof(ushort);

            for (int y = 0; y < height; y++)
            {
                byte* s = src + y * srcStride;
                ushort* d = dst + y * dstStride;

                for (int i = 0; i < countPerRow; i++)
                {
                    d[i] = (ushort)(s[i] << shift);
                }

                int validBytes = countPerRow * sizeof(ushort);
                ImageDataDtoOpsHelper.ZeroPadding((byte*)d, validBytes, dstStrideBytes);
            }
        }

        private static ImageDataDto CreateOutputLike(ImageDataDto src, bool outputManaged)
        {
            int width = src.ImageWidth;
            int height = src.ImageHeight;
            int channels = src.ImageChannel;

            int stride = checked(width * channels * 2); // ushort
            int size = checked(stride * height);

            if (outputManaged)
            {
                return new ImageDataDto
                {
                    ImageWidth = width,
                    ImageHeight = height,
                    ImageDepth = 16,
                    ImageBytes = new byte[size],
                    Image = IntPtr.Zero,
                    ImageChannel = channels,
                    StrideBytesPerRow = stride,
                    ImageMemoryMode = ImageMemoryMode.Managed
                };
            }
            else
            {
                IntPtr ptr = (IntPtr)NativeMemory.Alloc((nuint)size);

                return new ImageDataDto
                {
                    ImageWidth = width,
                    ImageHeight = height,
                    ImageDepth = 16,
                    Image = ptr,
                    ImageBytes = null,
                    ImageChannel = channels,
                    StrideBytesPerRow = stride,
                    ImageMemoryMode = ImageMemoryMode.Owned
                };
            }
        }

        private static void ValidateTargetRealDepth(int depth)
        {
            if (depth < 8 || depth > 16)
                throw new ArgumentOutOfRangeException(nameof(depth), "must be 8~16");
        }
    }
    #endregion
}

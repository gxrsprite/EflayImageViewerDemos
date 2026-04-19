using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;


public static unsafe class ImageDataDtoCropHelper
{
    /// <summary>
    /// 裁切结果，包含 DTO 和 Y 偏移
    /// </summary>
    public class CropBandResult
    {
        public ImageDataDto? Dto { get; set; }
        public int OriginalStartY { get; set; }
        public int ActualStartY { get; set; }
        public int RequestedCropHeight { get; set; }

        public int YOffset => ActualStartY - OriginalStartY;
    }
    /// <summary>
    /// 第一步：从原始图像中只按高度裁切，宽度保留原宽。
    /// 自动去除源 stride padding，输出为紧密连续内存。
    /// 确保裁切区域完全在原图内，无越界，所有像素不透明（Alpha=255）。
    /// 返回 CropBandResult，包含裁切的 band 和 Y 偏移，用于第二步补上越界。
    /// </summary>
    /// <param name="imageWidth">一般为2048</param>
    public static CropBandResult ExtractRowBandWithPaddingToDto(
        void* source,
        int imageWidth,
        int imageHeight,
        int centerY,
        int cropHeight,
        int pixelSize,
        int strideBytesPerRow,
        int? realDepth = null)
    {
        if (source == null) throw new ArgumentNullException(nameof(source));
        if (imageWidth <= 0) throw new ArgumentOutOfRangeException(nameof(imageWidth));
        if (imageHeight <= 0) throw new ArgumentOutOfRangeException(nameof(imageHeight));
        if (cropHeight <= 0) throw new ArgumentOutOfRangeException(nameof(cropHeight));
        if (pixelSize != 1 && pixelSize != 2) throw new ArgumentOutOfRangeException(nameof(pixelSize));
        if (strideBytesPerRow <= 0)
            strideBytesPerRow = imageWidth * pixelSize;

        int imageDepth = pixelSize * 8;
        int outputWidth = imageWidth;
        int originalStartY = centerY - (cropHeight / 2);
        int originalEndY = originalStartY + cropHeight;

        int actualStartY = Math.Max(0, Math.Min(originalStartY, imageHeight));
        int actualEndY = Math.Max(0, Math.Min(originalEndY, imageHeight));
        int outputHeight = Math.Max(0, actualEndY - actualStartY);

        int outputStride = outputWidth * pixelSize;

        if (outputHeight > 0)
        {
            byte* dstImage = (byte*)NativeMemory.Alloc((nuint)(outputStride * outputHeight));
            byte* dstAlpha = (byte*)NativeMemory.Alloc((nuint)(outputWidth * outputHeight));

            NativeMemory.Clear(dstImage, (nuint)(outputStride * outputHeight));
            NativeMemory.Clear(dstAlpha, (nuint)(outputWidth * outputHeight));

            byte* srcBase = (byte*)source;

            for (int dy = 0; dy < outputHeight; dy++)
            {
                int sy = actualStartY + dy;

                byte* dstRowImage = dstImage + dy * outputStride;
                byte* dstRowAlpha = dstAlpha + dy * outputWidth;

                byte* srcRow = srcBase + sy * strideBytesPerRow;
                Buffer.MemoryCopy(srcRow, dstRowImage, outputStride, outputStride);

                // 整行有效，alpha=255
                new Span<byte>(dstRowAlpha, outputWidth).Fill(255);
            }

            var dto = new ImageDataDto
            {
                ImageWidth = outputWidth,
                ImageHeight = outputHeight,
                ImageDepth = imageDepth,
                RealDepth = realDepth ?? imageDepth,
                Image = (IntPtr)dstImage,
                ImageBytes = null,
                Alpha = (IntPtr)dstAlpha,
                AlphaBytes = null,
                ImageChannel = 1,
                StrideBytesPerRow = 0,
                ImageMemoryMode = ImageMemoryMode.Owned,
                AlphaMemoryMode = ImageMemoryMode.Owned
            };

            return new CropBandResult
            {
                Dto = dto,
                OriginalStartY = originalStartY,
                ActualStartY = actualStartY,
                RequestedCropHeight = cropHeight
            };
        }
        else
        {
            byte* dstImage = (byte*)NativeMemory.Alloc(1);
            byte* dstAlpha = (byte*)NativeMemory.Alloc(1);

            var dto = new ImageDataDto
            {
                ImageWidth = outputWidth,
                ImageHeight = outputHeight,
                ImageDepth = imageDepth,
                RealDepth = realDepth ?? imageDepth,
                Image = (IntPtr)dstImage,
                ImageBytes = null,
                Alpha = (IntPtr)dstAlpha,
                AlphaBytes = null,
                ImageChannel = 1,
                StrideBytesPerRow = 0,
                ImageMemoryMode = ImageMemoryMode.Owned,
                AlphaMemoryMode = ImageMemoryMode.Owned
            };

            return new CropBandResult
            {
                Dto = dto,
                OriginalStartY = originalStartY,
                ActualStartY = actualStartY,
                RequestedCropHeight = cropHeight
            };
        }
    }

    /// <summary>
    /// 第一步重载：从 ImageDataDto 中抽取按高度裁切的整条 band。
    /// 输入可来自托管或非托管图像；输入 alpha 不参与，重新生成 band alpha。
    /// 确保裁切区域完全在原图内，无越界，所有像素不透明（Alpha=255）。
    /// 返回 CropBandResult，包含裁切的 band 和 Y 偏移，用于第二步补上越界。
    /// </summary>
    public static CropBandResult ExtractRowBandWithPaddingToDto(
        ImageDataDto sourceDto,
        int centerY,
        int cropHeight)
    {
        if (sourceDto == null) throw new ArgumentNullException(nameof(sourceDto));
        ValidateImageDtoForRead(sourceDto);

        int pixelSize = sourceDto.ImageDepth / 8;
        int stride = sourceDto.StrideBytesPerRow > 0
            ? sourceDto.StrideBytesPerRow
            : sourceDto.ImageWidth * pixelSize;

        if (sourceDto.ImageMemoryMode == ImageMemoryMode.Managed)
        {
            if (sourceDto.ImageBytes == null)
                throw new InvalidOperationException("sourceDto.ImageBytes 为空。");

            fixed (byte* pSrc = sourceDto.ImageBytes)
            {
                return ExtractRowBandWithPaddingToDto(
                    pSrc,
                    sourceDto.ImageWidth,
                    sourceDto.ImageHeight,
                    centerY,
                    cropHeight,
                    pixelSize,
                    stride,
                    sourceDto.RealDepth);
            }
        }
        else
        {
            if (sourceDto.Image == IntPtr.Zero)
                throw new InvalidOperationException("sourceDto.Image 为空。");

            return ExtractRowBandWithPaddingToDto(
                sourceDto.Image.ToPointer(),
                sourceDto.ImageWidth,
                sourceDto.ImageHeight,
                centerY,
                cropHeight,
                pixelSize,
                stride,
                sourceDto.RealDepth);
        }
    }

    /// <summary>
    /// 第二步：从第一步得到的 band 中按宽度和高度裁切。
    /// 支持越界透明，补上第一步的越界部分。
    /// 同时裁切 Image 和 Alpha。
    /// </summary>
    public static ImageDataDto CropWithPaddingFromDto(
        CropBandResult result,
        int centerX,
        int cropWidth)
    {
        if (result == null) throw new ArgumentNullException(nameof(result));
        if (result.Dto == null) throw new ArgumentNullException(nameof(result.Dto));
        ValidateImageDtoForRead(result.Dto);

        if (cropWidth <= 0) throw new ArgumentOutOfRangeException(nameof(cropWidth));
        int cropHeight = result.RequestedCropHeight;
        if (cropHeight <= 0) throw new ArgumentOutOfRangeException(nameof(cropHeight));
        if (result.Dto.ImageChannel != 1)
            throw new NotSupportedException("当前仅支持单通道灰度图。");

        int pixelSize = result.Dto.ImageDepth / 8;
        int srcWidth = result.Dto.ImageWidth;
        int srcHeight = result.Dto.ImageHeight;
        int srcStride = result.Dto.StrideBytesPerRow > 0
            ? result.Dto.StrideBytesPerRow
            : srcWidth * pixelSize;

        int dstWidth = cropWidth;
        int dstHeight = cropHeight;
        int dstStride = dstWidth * pixelSize;

        nuint dstImageBytesLen = checked((nuint)(dstStride * dstHeight));
        nuint dstAlphaBytesLen = checked((nuint)(dstWidth * dstHeight));

        byte* dstImage = (byte*)NativeMemory.Alloc(dstImageBytesLen);
        byte* dstAlpha = (byte*)NativeMemory.Alloc(dstAlphaBytesLen);

        NativeMemory.Clear(dstImage, dstImageBytesLen);
        NativeMemory.Clear(dstAlpha, dstAlphaBytesLen);

        int startX = centerX - (cropWidth / 2);
        int startY = result.OriginalStartY;

        if (result.Dto.ImageMemoryMode == ImageMemoryMode.Managed)
        {
            if (result.Dto.ImageBytes == null)
                throw new InvalidOperationException("result.Dto.ImageBytes 为空。");

            fixed (byte* pSrcImage = result.Dto.ImageBytes)
            {
                if (result.Dto.AlphaMemoryMode == ImageMemoryMode.Managed)
                {
                    if (result.Dto.AlphaBytes == null)
                        throw new InvalidOperationException("result.Dto.AlphaBytes 为空。");

                    fixed (byte* pSrcAlpha = result.Dto.AlphaBytes)
                    {
                        CropWidthHeightCore(
                            pSrcImage,
                            pSrcAlpha,
                            srcWidth,
                            srcHeight,
                            srcStride,
                            pixelSize,
                            startX,
                            startY,
                            result.ActualStartY,
                            dstWidth,
                            dstHeight,
                            dstImage,
                            dstAlpha);
                    }
                }
                else
                {
                    byte* pSrcAlpha = result.Dto.Alpha != IntPtr.Zero
                        ? (byte*)result.Dto.Alpha
                        : null;

                    CropWidthHeightCore(
                        pSrcImage,
                        pSrcAlpha,
                        srcWidth,
                        srcHeight,
                        srcStride,
                        pixelSize,
                        startX,
                        startY,
                        result.ActualStartY,
                        dstWidth,
                        dstHeight,
                        dstImage,
                        dstAlpha);
                }
            }
        }
        else
        {
            if (result.Dto.Image == IntPtr.Zero)
                throw new InvalidOperationException("result.Dto.Image 为空。");

            byte* pSrcImage = (byte*)result.Dto.Image;
            byte* pSrcAlpha = null;

            if (result.Dto.AlphaMemoryMode == ImageMemoryMode.Managed)
            {
                if (result.Dto.AlphaBytes == null)
                    throw new InvalidOperationException("result.Dto.AlphaBytes 为空。");

                fixed (byte* pAlphaManaged = result.Dto.AlphaBytes)
                {
                    pSrcAlpha = pAlphaManaged;

                    CropWidthHeightCore(
                        pSrcImage,
                        pSrcAlpha,
                        srcWidth,
                        srcHeight,
                        srcStride,
                        pixelSize,
                        startX,
                        startY,
                        result.ActualStartY,
                        dstWidth,
                        dstHeight,
                        dstImage,
                        dstAlpha);
                }
            }
            else
            {
                if (result.Dto.Alpha != IntPtr.Zero)
                    pSrcAlpha = (byte*)result.Dto.Alpha;

                CropWidthHeightCore(
                    pSrcImage,
                    pSrcAlpha,
                    srcWidth,
                    srcHeight,
                    srcStride,
                    pixelSize,
                    startX,
                    startY,
                    result.ActualStartY,
                    dstWidth,
                    dstHeight,
                    dstImage,
                    dstAlpha);
            }
        }

        return new ImageDataDto
        {
            ImageWidth = dstWidth,
            ImageHeight = dstHeight,
            ImageDepth = result.Dto.ImageDepth,
            RealDepth = result.Dto.RealDepth,
            Image = (IntPtr)dstImage,
            ImageBytes = null,
            Alpha = (IntPtr)dstAlpha,
            AlphaBytes = null,
            ImageChannel = 1,
            StrideBytesPerRow = 0,
            ImageMemoryMode = ImageMemoryMode.Owned,
            AlphaMemoryMode = ImageMemoryMode.Owned
        };
    }

    private static void CropWidthHeightCore(
        byte* srcImage,
        byte* srcAlpha,
        int srcWidth,
        int srcHeight,
        int srcStride,
        int pixelSize,
        int startX,
        int startY,
        int bandStartY,
        int dstWidth,
        int dstHeight,
        byte* dstImage,
        byte* dstAlpha)
    {
        int dstStride = dstWidth * pixelSize;

        for (int dy = 0; dy < dstHeight; dy++)
        {
            int sy = startY + dy;

            byte* dstRowImage = dstImage + dy * dstStride;
            byte* dstRowAlpha = dstAlpha + dy * dstWidth;

            if (sy < bandStartY || sy >= bandStartY + srcHeight)
            {
                // Y 方向越界：图像值填 255，alpha=0
                Unsafe.InitBlock(dstRowImage, 255, (uint)dstStride);
                Unsafe.InitBlock(dstRowAlpha, 0, (uint)dstWidth);
                continue;
            }

            int rowInBand = sy - bandStartY;
            byte* srcRowImage = srcImage + rowInBand * srcStride;
            byte* srcRowAlpha = srcAlpha != null ? srcAlpha + rowInBand * srcWidth : null;

            int copySrcX = Math.Max(0, startX);
            int copyDstX = Math.Max(0, -startX);
            int copyWidth = Math.Min(srcWidth - copySrcX, dstWidth - copyDstX);

            if (copyWidth <= 0)
            {
                // X 方向整行越界：图像值填 255，alpha=0
                Unsafe.InitBlock(dstRowImage, 255, (uint)dstStride);
                Unsafe.InitBlock(dstRowAlpha, 0, (uint)dstWidth);
                continue;
            }

            // 左侧越界填充
            int leftPad = copyDstX;
            if (leftPad > 0)
            {
                Unsafe.InitBlock(dstRowImage, 255, (uint)(leftPad * pixelSize));
                Unsafe.InitBlock(dstRowAlpha, 0, (uint)leftPad);
            }

            // 拷贝有效部分
            Buffer.MemoryCopy(
                srcRowImage + copySrcX * pixelSize,
                dstRowImage + leftPad * pixelSize,
                (dstWidth - leftPad) * pixelSize,
                copyWidth * pixelSize);

            if (srcRowAlpha != null)
            {
                Buffer.MemoryCopy(
                    srcRowAlpha + copySrcX,
                    dstRowAlpha + leftPad,
                    dstWidth - leftPad,
                    copyWidth);
            }
            else
            {
                // 输入没有 alpha，就把有效区域设为 255
                Unsafe.InitBlock(dstRowAlpha + leftPad, 255, (uint)copyWidth);
            }

            // 右侧越界填充
            int rightPad = dstWidth - leftPad - copyWidth;
            if (rightPad > 0)
            {
                Unsafe.InitBlock(dstRowImage + (leftPad + copyWidth) * pixelSize, 255, (uint)(rightPad * pixelSize));
                Unsafe.InitBlock(dstRowAlpha + leftPad + copyWidth, 0, (uint)rightPad);
            }
        }
    }

    private static void ValidateImageDtoForRead(ImageDataDto dto)
    {
        if (dto.ImageWidth <= 0) throw new ArgumentOutOfRangeException(nameof(dto.ImageWidth));
        if (dto.ImageHeight <= 0) throw new ArgumentOutOfRangeException(nameof(dto.ImageHeight));
        if (dto.ImageDepth != 8 && dto.ImageDepth != 16)
            throw new NotSupportedException("仅支持 8bit/16bit 图像。");
        if (dto.ImageChannel != 1)
            throw new NotSupportedException("当前仅支持单通道灰度图。");

        bool hasUnmanagedImage = dto.Image != IntPtr.Zero &&
                                 (dto.ImageMemoryMode == ImageMemoryMode.Owned ||
                                  dto.ImageMemoryMode == ImageMemoryMode.Borrowed);

        bool hasManagedImage = dto.ImageBytes != null &&
                               dto.ImageMemoryMode == ImageMemoryMode.Managed;

        if (!hasUnmanagedImage && !hasManagedImage)
            throw new InvalidOperationException("ImageDataDto 没有可读的图像数据。");
    }

}
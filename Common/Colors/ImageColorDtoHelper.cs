using System.Runtime.InteropServices;

public static unsafe class ImageColorDtoHelper
{
    #region Validate

    public static void Validate(ImageColorDto src)
    {
        if (src == null) throw new ArgumentNullException(nameof(src));
        src.ValidateBasic();

        if (src.ColorSpace != ImageColorSpace.RGB)
            throw new NotSupportedException("Only RGB color space is supported.");

        if (src.StorageLayout != ImageStorageLayout.Interleaved)
            throw new NotSupportedException("Only interleaved color layout is supported.");

        if (src.ImageChannel != 3)
            throw new NotSupportedException("Currently only 3-channel RGB/BGR is supported.");

        if (src.ImageDepth != 8 && src.ImageDepth != 16)
            throw new NotSupportedException("Only 8/16-bit RGB/BGR is supported.");
    }

    #endregion

    #region Stride

    public static int GetStrideBytesPerRow(ImageColorDto src)
    {
        if (src == null) throw new ArgumentNullException(nameof(src));
        if (src.StrideBytesPerRow > 0)
            return src.StrideBytesPerRow;

        checked
        {
            return src.ImageWidth * src.ImageChannel * (src.ImageDepth / 8);
        }
    }

    #endregion

    #region Clone

    public static ImageColorDto Clone(ImageColorDto src, MemoryConvertType convertType = MemoryConvertType.AsSame, bool cloneAlpha = true)
    {
        Validate(src);

        bool outputManaged = convertType switch
        {
            MemoryConvertType.AsSame => src.ImageMemoryMode == ImageMemoryMode.Managed,
            MemoryConvertType.ToManaged => true,
            MemoryConvertType.ToUnmanaged => false,
            _ => throw new ArgumentOutOfRangeException(nameof(convertType))
        };

        return Clone(src, outputManaged, cloneAlpha);
    }

    public static ImageColorDto Clone(ImageColorDto src, bool outputManaged = false, bool cloneAlpha = true)
    {
        Validate(src);

        int stride = GetStrideBytesPerRow(src);
        int imageBytes = checked(stride * src.ImageHeight);
        int alphaBytes = (cloneAlpha && src.HasAnyAlpha) ? checked(src.ImageWidth * src.ImageHeight) : 0;

        IntPtr dstImage = IntPtr.Zero;
        IntPtr dstAlpha = IntPtr.Zero;
        byte[]? dstImageBytes = null;
        byte[]? dstAlphaBytes = null;

        try
        {
            if (outputManaged)
            {
                dstImageBytes = new byte[imageBytes];
                if (alphaBytes > 0) dstAlphaBytes = new byte[alphaBytes];

                fixed (byte* pDst = dstImageBytes)
                fixed (byte* pDstA = dstAlphaBytes ?? Array.Empty<byte>())
                {
                    if (src.HasUnmanagedImage)
                        Buffer.MemoryCopy(src.Image.ToPointer(), pDst, imageBytes, imageBytes);
                    else
                    {
                        fixed (byte* pSrc = src.ImageBytes!)
                            Buffer.MemoryCopy(pSrc, pDst, imageBytes, imageBytes);
                    }

                    if (alphaBytes > 0)
                    {
                        if (src.HasUnmanagedAlpha)
                            Buffer.MemoryCopy(src.Alpha.ToPointer(), pDstA, alphaBytes, alphaBytes);
                        else
                        {
                            fixed (byte* pSrcA = src.AlphaBytes!)
                                Buffer.MemoryCopy(pSrcA, pDstA, alphaBytes, alphaBytes);
                        }
                    }
                }
            }
            else
            {
                dstImage = (IntPtr)NativeMemory.Alloc((nuint)imageBytes);
                if (src.HasUnmanagedImage)
                    Buffer.MemoryCopy(src.Image.ToPointer(), dstImage.ToPointer(), imageBytes, imageBytes);
                else
                {
                    fixed (byte* pSrc = src.ImageBytes!)
                        Buffer.MemoryCopy(pSrc, dstImage.ToPointer(), imageBytes, imageBytes);
                }

                if (alphaBytes > 0)
                {
                    dstAlpha = (IntPtr)NativeMemory.Alloc((nuint)alphaBytes);
                    if (src.HasUnmanagedAlpha)
                        Buffer.MemoryCopy(src.Alpha.ToPointer(), dstAlpha.ToPointer(), alphaBytes, alphaBytes);
                    else
                    {
                        fixed (byte* pSrcA = src.AlphaBytes!)
                            Buffer.MemoryCopy(pSrcA, dstAlpha.ToPointer(), alphaBytes, alphaBytes);
                    }
                }
            }

            return new ImageColorDto
            {
                ImageWidth = src.ImageWidth,
                ImageHeight = src.ImageHeight,
                ImageDepth = src.ImageDepth,
                RealDepth = src.RealDepth,
                Image = dstImage,
                ImageBytes = dstImageBytes,
                Alpha = dstAlpha,
                AlphaBytes = dstAlphaBytes,
                ImageChannel = src.ImageChannel,
                StrideBytesPerRow = stride,
                ImageMemoryMode = outputManaged ? ImageMemoryMode.Managed : ImageMemoryMode.Owned,
                AlphaMemoryMode = alphaBytes > 0
                    ? (outputManaged ? ImageMemoryMode.Managed : ImageMemoryMode.Owned)
                    : ImageMemoryMode.None,
                ColorSpace = src.ColorSpace,
                StorageLayout = src.StorageLayout,
                RgbOrder = src.RgbOrder,
                AlphaMode = alphaBytes > 0 ? ImageAlphaMode.SeparatePlane8Bit : ImageAlphaMode.None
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

}
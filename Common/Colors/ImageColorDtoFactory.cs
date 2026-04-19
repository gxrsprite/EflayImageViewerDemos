using System;

public static class ImageColorDtoFactory
{
    public static ImageColorDto FromManaged(
        byte[] imageBytes,
        int width,
        int height,
        int depth,
        int channel,
        ImageColorSpace colorSpace,
        ImageStorageLayout storageLayout,
        ImageRgbOrder rgbOrder,
        ImageAlphaMode alphaMode = ImageAlphaMode.None,
        byte[]? alphaBytes = null,
        int strideBytesPerRow = 0,
        int realDepth = 0)
    {
        if (imageBytes == null) throw new ArgumentNullException(nameof(imageBytes));

        return new ImageColorDto
        {
            ImageWidth = width,
            ImageHeight = height,
            ImageDepth = depth,
            RealDepth = realDepth == 0 ? depth : realDepth,
            Image = IntPtr.Zero,
            ImageBytes = imageBytes,
            Alpha = IntPtr.Zero,
            AlphaBytes = alphaBytes,
            ImageChannel = channel,
            StrideBytesPerRow = strideBytesPerRow,
            ImageMemoryMode = ImageMemoryMode.Managed,
            AlphaMemoryMode = alphaBytes != null ? ImageMemoryMode.Managed : ImageMemoryMode.None,
            ColorSpace = colorSpace,
            StorageLayout = storageLayout,
            RgbOrder = rgbOrder,
            AlphaMode = alphaMode
        };
    }

    public static ImageColorDto FromUnmanaged(
        IntPtr image,
        int width,
        int height,
        int depth,
        int channel,
        ImageColorSpace colorSpace,
        ImageStorageLayout storageLayout,
        ImageRgbOrder rgbOrder,
        ImageAlphaMode alphaMode = ImageAlphaMode.None,
        IntPtr alpha = default,
        int strideBytesPerRow = 0,
        int realDepth = 0,
        bool owned = false)
    {
        return new ImageColorDto
        {
            ImageWidth = width,
            ImageHeight = height,
            ImageDepth = depth,
            RealDepth = realDepth == 0 ? depth : realDepth,
            Image = image,
            ImageBytes = null,
            Alpha = alpha,
            AlphaBytes = null,
            ImageChannel = channel,
            StrideBytesPerRow = strideBytesPerRow,
            ImageMemoryMode = owned ? ImageMemoryMode.Owned : ImageMemoryMode.Borrowed,
            AlphaMemoryMode = alpha != IntPtr.Zero
                ? (owned ? ImageMemoryMode.Owned : ImageMemoryMode.Borrowed)
                : ImageMemoryMode.None,
            ColorSpace = colorSpace,
            StorageLayout = storageLayout,
            RgbOrder = rgbOrder,
            AlphaMode = alphaMode
        };
    }
}
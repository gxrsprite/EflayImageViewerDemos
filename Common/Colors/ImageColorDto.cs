public class ImageColorDto : ImageBufferDtoBase
{
    public ImageColorDto(bool enableFinalizerFallback = true)
        : base(enableFinalizerFallback)
    {
    }

    public ImageColorSpace ColorSpace { get; set; } = ImageColorSpace.Unknown;

    public ImageStorageLayout StorageLayout { get; set; } = ImageStorageLayout.Unknown;

    public ImageRgbOrder RgbOrder { get; set; } = ImageRgbOrder.Unknown;

    public ImageAlphaMode AlphaMode { get; set; } = ImageAlphaMode.None;

    public override void ValidateBasic()
    {
        base.ValidateBasic();

        if (ColorSpace == ImageColorSpace.Unknown)
            throw new InvalidOperationException("ColorSpace must be specified.");

        if (StorageLayout == ImageStorageLayout.Unknown)
            throw new InvalidOperationException("StorageLayout must be specified.");
    }
}

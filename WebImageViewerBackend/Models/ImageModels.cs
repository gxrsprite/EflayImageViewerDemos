public class ImageInfo
{
    public int imageHeight { get; set; }
    public int imageWidth { get; set; }
    public int imageDepth { get; set; }
    public int realDepth { get; set; }
    public int imageChannel { get; set; }
}

public class FileLoadRequest
{
    public string FilePath { get; set; }
    public ImageInfo ImageInfo { get; set; }
}

public class LoadImageResponse
{
    public Guid ImageId { get; set; }
    public int ImageWidth { get; set; }
    public int ImageHeight { get; set; }
}

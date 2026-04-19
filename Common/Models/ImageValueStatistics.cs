public sealed class ImageValueStatistics
{
    public ImageValueStatistics()
    {
    }

    public ImageValueStatistics(long c0, long c1, long c254, long c255, long total)
    {
        Count0 = c0;
        Count1 = c1;
        Count254 = c254;
        Count255 = c255;
        TotalBytes = total;
    }

    public long TotalBytes { get; init; }

    public long Count0 { get; init; }
    public long Count1 { get; init; }
    public long Count254 { get; init; }
    public long Count255 { get; init; }

    public double Percent0 => TotalBytes == 0 ? 0 : Count0 * 100.0 / TotalBytes;
    public double Percent1 => TotalBytes == 0 ? 0 : Count1 * 100.0 / TotalBytes;
    public double Percent254 => TotalBytes == 0 ? 0 : Count254 * 100.0 / TotalBytes;
    public double Percent255 => TotalBytes == 0 ? 0 : Count255 * 100.0 / TotalBytes;

    public override string ToString()
    {
        return
            $"Total={TotalBytes}, " +
            $"0x00={Count0} ({Percent0:F2}%), " +
            $"0x01={Count1} ({Percent1:F2}%), " +
            $"0xFE={Count254} ({Percent254:F2}%), " +
            $"0xFF={Count255} ({Percent255:F2}%)";
    }
}
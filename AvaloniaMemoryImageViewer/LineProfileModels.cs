namespace AvaloniaMemoryImageViewer;

public sealed class LineProfileSampleResult
{
    public required double[] Distances { get; init; }

    public required double[] Values { get; init; }

    public required string ValueLabel { get; init; }
}

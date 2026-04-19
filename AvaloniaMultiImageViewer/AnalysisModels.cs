namespace AvaloniaMemoryImageViewer;

public enum AnalysisSampleStage
{
    BeforeNormalize = 0,
    BeforePseudoColor = 1
}

public enum AnalysisInteractionMode
{
    None = 0,
    LineProfile = 1,
    RoiStatistics = 2,
    Histogram = 3
}

public sealed class RoiStatisticsResult
{
    public required string ValueLabel { get; init; }

    public required int X { get; init; }

    public required int Y { get; init; }

    public required int Width { get; init; }

    public required int Height { get; init; }

    public required long PixelCount { get; init; }

    public required int Min { get; init; }

    public required int Max { get; init; }

    public required double Mean { get; init; }

    public required double StdDev { get; init; }

    public required double Sum { get; init; }
}

public sealed class HistogramResult
{
    public required string ValueLabel { get; init; }

    public required double[] BinCenters { get; init; }

    public required double[] Counts { get; init; }

    public required int Min { get; init; }

    public required int Max { get; init; }

    public required long PixelCount { get; init; }
}

public sealed class PixelInspectorResult
{
    public required int X { get; init; }

    public required int Y { get; init; }

    public required string RawText { get; init; }

    public required string DisplayText { get; init; }
}

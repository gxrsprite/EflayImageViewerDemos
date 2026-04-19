namespace Common.Analysis;

public sealed class PixelInspectRequest
{
    public required GetRegionRequest Region { get; init; }

    public required int X { get; init; }

    public required int Y { get; init; }
}

public sealed class LineProfileRequest
{
    public required GetRegionRequest Region { get; init; }

    public required int X0 { get; init; }

    public required int Y0 { get; init; }

    public required int X1 { get; init; }

    public required int Y1 { get; init; }
}

public sealed class RoiRequest
{
    public required GetRegionRequest Region { get; init; }

    public required int X0 { get; init; }

    public required int Y0 { get; init; }

    public required int X1 { get; init; }

    public required int Y1 { get; init; }
}

public sealed class PixelInspectorResult
{
    public required int X { get; init; }

    public required int Y { get; init; }

    public required string RawText { get; init; }

    public required string DisplayText { get; init; }
}

public sealed class LineProfileResult
{
    public required double[] Distances { get; init; }

    public required double[] Values { get; init; }

    public required string ValueLabel { get; init; }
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

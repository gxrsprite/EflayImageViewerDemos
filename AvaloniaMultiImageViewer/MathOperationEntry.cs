namespace AvaloniaMemoryImageViewer;

public sealed record MathOperationEntry(
    MathOperationType Type,
    double? Parameter,
    MathOperationStage Stage = MathOperationStage.BeforeTone);

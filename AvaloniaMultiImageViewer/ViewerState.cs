namespace AvaloniaMemoryImageViewer;

public sealed class ViewerState
{
    public List<MathOperationEntry> MathOperations { get; } = [];

    public double Scale { get; set; } = 1.0;

    public int CenterX { get; set; }

    public int CenterY { get; set; }

    public int ViewWidth { get; set; }

    public int ViewHeight { get; set; }

    public double Brightness { get; set; }

    public double Contrast { get; set; }

    public bool EnablePseudoColor { get; set; }

    public PseudoColorMapType PseudoColorMapType { get; set; } = PseudoColorMapType.Jet;

    public int RotationDegrees { get; set; }

    public bool FlipHorizontal { get; set; }

    public bool FlipVertical { get; set; }

    public bool Normalize { get; set; }

    public bool HasMathOperations => MathOperations.Count > 0;
}

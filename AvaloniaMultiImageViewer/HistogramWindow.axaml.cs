using Avalonia.Controls;
using Avalonia.Markup.Xaml;
using ScottPlot.Avalonia;

namespace AvaloniaMemoryImageViewer;

public partial class HistogramWindow : Window
{
    private readonly ComboBox _sampleStageComboBox = null!;
    private readonly TextBlock _summaryTextBlock = null!;
    private readonly AvaPlot _histogramPlot = null!;

    public event Action<AnalysisSampleStage>? SampleStageChanged;

    public HistogramWindow()
    {
        InitializeComponent();
        _sampleStageComboBox = this.FindControl<ComboBox>("SampleStageComboBox")
            ?? throw new InvalidOperationException("SampleStageComboBox not found.");
        _summaryTextBlock = this.FindControl<TextBlock>("SummaryTextBlock")
            ?? throw new InvalidOperationException("SummaryTextBlock not found.");
        _histogramPlot = this.FindControl<AvaPlot>("HistogramPlot")
            ?? throw new InvalidOperationException("HistogramPlot not found.");
        _sampleStageComboBox.SelectionChanged += SampleStageComboBox_OnSelectionChanged;
    }

    public AnalysisSampleStage SelectedStage =>
        _sampleStageComboBox.SelectedIndex == 1
            ? AnalysisSampleStage.BeforePseudoColor
            : AnalysisSampleStage.BeforeNormalize;

    public void UpdateHistogram(HistogramResult result)
    {
        _histogramPlot.Plot.Clear();
        var histogramLine = _histogramPlot.Plot.Add.Scatter(result.BinCenters, result.Counts);
        histogramLine.MarkerSize = 0;
        histogramLine.LineWidth = 2;
        _histogramPlot.Plot.Title("Histogram");
        _histogramPlot.Plot.XLabel(result.ValueLabel);
        _histogramPlot.Plot.YLabel("Count");
        _histogramPlot.Plot.Grid.IsVisible = false;
        _histogramPlot.Plot.Axes.AutoScale();
        _summaryTextBlock.Text = $"Range {result.Min} - {result.Max} | Pixels {result.PixelCount}";
        _histogramPlot.Refresh();
    }

    private void InitializeComponent()
    {
        AvaloniaXamlLoader.Load(this);
    }

    private void SampleStageComboBox_OnSelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        SampleStageChanged?.Invoke(SelectedStage);
    }
}

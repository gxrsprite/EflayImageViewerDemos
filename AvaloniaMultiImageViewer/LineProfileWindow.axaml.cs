using Avalonia.Controls;
using Avalonia.Markup.Xaml;
using ScottPlot.Avalonia;

namespace AvaloniaMemoryImageViewer;

public partial class LineProfileWindow : Window
{
    private readonly ComboBox _sampleStageComboBox = null!;
    private readonly AvaPlot _profilePlot = null!;

    public event Action<AnalysisSampleStage>? SampleStageChanged;

    public LineProfileWindow()
    {
        InitializeComponent();
        _sampleStageComboBox = this.FindControl<ComboBox>("SampleStageComboBox")
            ?? throw new InvalidOperationException("SampleStageComboBox not found.");
        _profilePlot = this.FindControl<AvaPlot>("ProfilePlot")
            ?? throw new InvalidOperationException("ProfilePlot not found.");
        _sampleStageComboBox.SelectionChanged += SampleStageComboBox_OnSelectionChanged;
    }

    public AnalysisSampleStage SelectedStage =>
        _sampleStageComboBox.SelectedIndex == 1
            ? AnalysisSampleStage.BeforePseudoColor
            : AnalysisSampleStage.BeforeNormalize;

    public void UpdateProfile(LineProfileSampleResult result)
    {
        _profilePlot.Plot.Clear();
        var profileLine = _profilePlot.Plot.Add.Scatter(result.Distances, result.Values);
        profileLine.MarkerSize = 0;
        profileLine.LineWidth = 2;
        _profilePlot.Plot.Title("Line Profile");
        _profilePlot.Plot.XLabel("Distance (px)");
        _profilePlot.Plot.YLabel(result.ValueLabel);
        _profilePlot.Plot.Grid.IsVisible = false;
        _profilePlot.Plot.Axes.AutoScale();
        _profilePlot.Refresh();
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

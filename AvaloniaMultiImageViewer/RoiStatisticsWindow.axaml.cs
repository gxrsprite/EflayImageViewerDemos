using Avalonia.Controls;
using Avalonia.Markup.Xaml;

namespace AvaloniaMemoryImageViewer;

public partial class RoiStatisticsWindow : Window
{
    private readonly ComboBox _sampleStageComboBox = null!;
    private readonly TextBlock _roiTextBlock = null!;
    private readonly TextBlock _pixelsTextBlock = null!;
    private readonly TextBlock _minTextBlock = null!;
    private readonly TextBlock _maxTextBlock = null!;
    private readonly TextBlock _meanTextBlock = null!;
    private readonly TextBlock _stdDevTextBlock = null!;
    private readonly TextBlock _sumTextBlock = null!;
    private readonly TextBlock _valueTypeTextBlock = null!;

    public event Action<AnalysisSampleStage>? SampleStageChanged;

    public RoiStatisticsWindow()
    {
        InitializeComponent();
        _sampleStageComboBox = this.FindControl<ComboBox>("SampleStageComboBox")
            ?? throw new InvalidOperationException("SampleStageComboBox not found.");
        _roiTextBlock = this.FindControl<TextBlock>("RoiTextBlock")
            ?? throw new InvalidOperationException("RoiTextBlock not found.");
        _pixelsTextBlock = this.FindControl<TextBlock>("PixelsTextBlock")
            ?? throw new InvalidOperationException("PixelsTextBlock not found.");
        _minTextBlock = this.FindControl<TextBlock>("MinTextBlock")
            ?? throw new InvalidOperationException("MinTextBlock not found.");
        _maxTextBlock = this.FindControl<TextBlock>("MaxTextBlock")
            ?? throw new InvalidOperationException("MaxTextBlock not found.");
        _meanTextBlock = this.FindControl<TextBlock>("MeanTextBlock")
            ?? throw new InvalidOperationException("MeanTextBlock not found.");
        _stdDevTextBlock = this.FindControl<TextBlock>("StdDevTextBlock")
            ?? throw new InvalidOperationException("StdDevTextBlock not found.");
        _sumTextBlock = this.FindControl<TextBlock>("SumTextBlock")
            ?? throw new InvalidOperationException("SumTextBlock not found.");
        _valueTypeTextBlock = this.FindControl<TextBlock>("ValueTypeTextBlock")
            ?? throw new InvalidOperationException("ValueTypeTextBlock not found.");
        _sampleStageComboBox.SelectionChanged += SampleStageComboBox_OnSelectionChanged;
    }

    public AnalysisSampleStage SelectedStage =>
        _sampleStageComboBox.SelectedIndex == 1
            ? AnalysisSampleStage.BeforePseudoColor
            : AnalysisSampleStage.BeforeNormalize;

    public void UpdateStatistics(RoiStatisticsResult result)
    {
        _roiTextBlock.Text = $"({result.X}, {result.Y}) {result.Width} x {result.Height}";
        _pixelsTextBlock.Text = result.PixelCount.ToString();
        _minTextBlock.Text = result.Min.ToString();
        _maxTextBlock.Text = result.Max.ToString();
        _meanTextBlock.Text = result.Mean.ToString("F3");
        _stdDevTextBlock.Text = result.StdDev.ToString("F3");
        _sumTextBlock.Text = result.Sum.ToString("F3");
        _valueTypeTextBlock.Text = result.ValueLabel;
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

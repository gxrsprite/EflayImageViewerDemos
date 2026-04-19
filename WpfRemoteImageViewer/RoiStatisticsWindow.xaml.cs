using Common.Analysis;
using System.Windows;

namespace WpfRemoteImageViewer;

public partial class RoiStatisticsWindow : Window
{
    public RoiStatisticsWindow()
    {
        InitializeComponent();
    }

    public void UpdateStatistics(RoiStatisticsResult result)
    {
        RoiText.Text = $"ROI: ({result.X}, {result.Y}) {result.Width} x {result.Height}";
        PixelsText.Text = $"Pixels: {result.PixelCount}";
        MinText.Text = $"Min: {result.Min}";
        MaxText.Text = $"Max: {result.Max}";
        MeanText.Text = $"Mean: {result.Mean:F3}";
        StdDevText.Text = $"StdDev: {result.StdDev:F3}";
        SumText.Text = $"Sum: {result.Sum:F3}";
        ValueTypeText.Text = $"Value Type: {result.ValueLabel}";
    }
}

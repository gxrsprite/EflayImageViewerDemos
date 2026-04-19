using Common.Analysis;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace WpfRemoteImageViewer;

public partial class HistogramWindow : Window
{
    private HistogramResult? _current;

    public HistogramWindow()
    {
        InitializeComponent();
    }

    public void UpdateHistogram(HistogramResult result)
    {
        _current = result;
        SummaryText.Text = $"Range {result.Min} - {result.Max} | Pixels {result.PixelCount} | {result.ValueLabel}";
        Redraw();
    }

    private void PlotCanvas_OnSizeChanged(object sender, SizeChangedEventArgs e)
    {
        Redraw();
    }

    private void Redraw()
    {
        PlotCanvas.Children.Clear();
        if (_current is null || _current.Counts.Length == 0)
            return;

        double width = Math.Max(1, PlotCanvas.ActualWidth);
        double height = Math.Max(1, PlotCanvas.ActualHeight);

        double maxCount = Math.Max(1, _current.Counts.Max());
        int n = _current.Counts.Length;
        double barWidth = width / n;

        for (int i = 0; i < n; i++)
        {
            double barHeight = (_current.Counts[i] / maxCount) * height;
            Rectangle rect = new()
            {
                Width = Math.Max(1, barWidth - 1),
                Height = Math.Max(1, barHeight),
                Fill = Brushes.Orange
            };

            Canvas.SetLeft(rect, i * barWidth);
            Canvas.SetTop(rect, height - barHeight);
            PlotCanvas.Children.Add(rect);
        }
    }
}



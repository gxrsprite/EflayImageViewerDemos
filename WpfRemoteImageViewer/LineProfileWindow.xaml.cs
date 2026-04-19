using Common.Analysis;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace WpfRemoteImageViewer;

public partial class LineProfileWindow : Window
{
    private LineProfileResult? _current;

    public LineProfileWindow()
    {
        InitializeComponent();
    }

    public void UpdateProfile(LineProfileResult result)
    {
        _current = result;
        SummaryText.Text = $"{result.ValueLabel} | Samples: {result.Values.Length}";
        Redraw();
    }

    private void PlotCanvas_OnSizeChanged(object sender, SizeChangedEventArgs e)
    {
        Redraw();
    }

    private void Redraw()
    {
        PlotCanvas.Children.Clear();
        if (_current is null || _current.Values.Length < 2)
            return;

        double width = Math.Max(1, PlotCanvas.ActualWidth);
        double height = Math.Max(1, PlotCanvas.ActualHeight);

        double min = _current.Values.Min();
        double max = _current.Values.Max();
        double range = Math.Max(1e-6, max - min);

        int n = _current.Values.Length;
        Polyline line = new()
        {
            Stroke = Brushes.Orange,
            StrokeThickness = 1.5
        };

        for (int i = 0; i < n; i++)
        {
            double x = i * (width / (n - 1));
            double y = height - ((_current.Values[i] - min) / range * height);
            line.Points.Add(new Point(x, y));
        }

        PlotCanvas.Children.Add(line);
    }
}



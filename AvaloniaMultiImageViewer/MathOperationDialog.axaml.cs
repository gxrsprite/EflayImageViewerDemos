using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;

namespace AvaloniaMemoryImageViewer;

public partial class MathOperationDialog : Window
{
    private TextBlock _descriptionTextBlock = null!;
    private TextBlock _hintTextBlock = null!;
    private TextBlock _valueLabelTextBlock = null!;
    private TextBox _valueTextBox = null!;
    private TextBlock _errorTextBlock = null!;

    public MathOperationDialog()
    {
        InitializeComponent();
        BindControls();
    }

    public double? ResultValue { get; private set; }

    public event Func<double, Task>? PreviewRequested;

    public static async Task<double?> ShowAsync(
        Window owner,
        string title,
        string description,
        string hint,
        string label,
        double defaultValue,
        Func<double, Task>? previewRequested = null)
    {
        MathOperationDialog dialog = new();
        dialog.Title = title;
        dialog._descriptionTextBlock.Text = description;
        dialog._hintTextBlock.Text = hint;
        dialog._valueLabelTextBlock.Text = label;
        dialog._valueTextBox.Text = defaultValue.ToString("G");
        if (previewRequested is not null)
        {
            dialog.PreviewRequested += previewRequested;
        }

        return await dialog.ShowDialog<double?>(owner);
    }

    private void InitializeComponent()
    {
        AvaloniaXamlLoader.Load(this);
    }

    private void BindControls()
    {
        _descriptionTextBlock = this.FindControl<TextBlock>("DescriptionTextBlock")
            ?? throw new InvalidOperationException("DescriptionTextBlock not found.");
        _hintTextBlock = this.FindControl<TextBlock>("HintTextBlock")
            ?? throw new InvalidOperationException("HintTextBlock not found.");
        _valueLabelTextBlock = this.FindControl<TextBlock>("ValueLabelTextBlock")
            ?? throw new InvalidOperationException("ValueLabelTextBlock not found.");
        _valueTextBox = this.FindControl<TextBox>("ValueTextBox")
            ?? throw new InvalidOperationException("ValueTextBox not found.");
        _errorTextBlock = this.FindControl<TextBlock>("ErrorTextBlock")
            ?? throw new InvalidOperationException("ErrorTextBlock not found.");
    }

    private void ApplyButton_OnClick(object? sender, RoutedEventArgs e)
    {
        if (!TryGetValue(out double value))
        {
            return;
        }

        ResultValue = value;
        Close(ResultValue);
    }

    private async void PreviewButton_OnClick(object? sender, RoutedEventArgs e)
    {
        if (!TryGetValue(out double value))
        {
            return;
        }

        if (PreviewRequested is null)
            return;

        _errorTextBlock.Text = string.Empty;

        try
        {
            await PreviewRequested.Invoke(value);
        }
        catch (Exception ex)
        {
            _errorTextBlock.Text = ex.Message;
        }
    }

    private void CancelButton_OnClick(object? sender, RoutedEventArgs e)
    {
        Close(null);
    }

    private bool TryGetValue(out double value)
    {
        if (!double.TryParse(_valueTextBox.Text, out value) || double.IsNaN(value) || double.IsInfinity(value))
        {
            _errorTextBlock.Text = "Please enter a valid number.";
            return false;
        }

        _errorTextBlock.Text = string.Empty;
        return true;
    }
}

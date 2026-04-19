using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;

namespace AvaloniaMemoryImageViewer;

public partial class MainWindow : Window
{
    private readonly ViewerWorkspace _workspace;
    private ListBox _documentListBox = null!;
    private TextBlock _documentCountTextBlock = null!;
    private TextBlock _statusTextBlock = null!;

    public MainWindow()
    {
        _workspace = ((App)Application.Current!).Workspace;
        InitializeComponent();
        BindControls();
        _workspace.DocumentsChanged += WorkspaceOnDocumentsChanged;
        RefreshDocuments();
    }

    protected override void OnClosed(EventArgs e)
    {
        _workspace.DocumentsChanged -= WorkspaceOnDocumentsChanged;

        foreach (ImageDocumentWindow document in _workspace.Documents.ToArray())
        {
            document.Close();
        }

        base.OnClosed(e);
    }

    private void InitializeComponent()
    {
        AvaloniaXamlLoader.Load(this);
    }

    private void BindControls()
    {
        _documentListBox = this.FindControl<ListBox>("DocumentListBox")
            ?? throw new InvalidOperationException("DocumentListBox not found.");
        _documentCountTextBlock = this.FindControl<TextBlock>("DocumentCountTextBlock")
            ?? throw new InvalidOperationException("DocumentCountTextBlock not found.");
        _statusTextBlock = this.FindControl<TextBlock>("StatusTextBlock")
            ?? throw new InvalidOperationException("StatusTextBlock not found.");
    }

    private async void OpenMenuItem_OnClick(object? sender, RoutedEventArgs e)
    {
        await _workspace.OpenGrayscaleImagesAsync(this);
    }

    private async void OpenColorMenuItem_OnClick(object? sender, RoutedEventArgs e)
    {
        await _workspace.OpenColorImagesAsync(this);
    }

    private void ActivateSelectedButton_OnClick(object? sender, RoutedEventArgs e)
    {
        _workspace.Activate(GetSelectedDocument());
    }

    private void CloseSelectedButton_OnClick(object? sender, RoutedEventArgs e)
    {
        _workspace.Close(GetSelectedDocument());
    }

    private void DocumentListBox_OnDoubleTapped(object? sender, TappedEventArgs e)
    {
        _workspace.Activate(GetSelectedDocument());
    }

    private void WorkspaceOnDocumentsChanged()
    {
        RefreshDocuments();
    }

    private void RefreshDocuments()
    {
        ImageDocumentWindow? selectedDocument = GetSelectedDocument();
        List<DocumentListItem> items = _workspace.Documents
            .Select(document => new DocumentListItem(document))
            .ToList();

        _documentListBox.ItemsSource = items;
        _documentCountTextBlock.Text = $"({items.Count})";
        _statusTextBlock.Text = items.Count == 0
            ? "Open one or more images. Each image appears in its own document window."
            : $"Opened {items.Count} document window(s).";

        if (selectedDocument is not null)
        {
            _documentListBox.SelectedItem = items.FirstOrDefault(item => ReferenceEquals(item.Document, selectedDocument));
        }
    }

    private ImageDocumentWindow? GetSelectedDocument()
    {
        return (_documentListBox.SelectedItem as DocumentListItem)?.Document;
    }

    private sealed record DocumentListItem(ImageDocumentWindow Document)
    {
        public string Title => Document.DisplayName;

        public string Subtitle => string.IsNullOrWhiteSpace(Document.FilePath)
            ? "Not loaded"
            : Document.FilePath;
    }
}

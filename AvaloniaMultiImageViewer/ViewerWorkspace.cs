using Avalonia.Controls;
using Avalonia.Platform.Storage;

namespace AvaloniaMemoryImageViewer;

public sealed class ViewerWorkspace
{
    private readonly List<ImageDocumentWindow> _documents = [];

    public event Action? DocumentsChanged;

    public IReadOnlyList<ImageDocumentWindow> Documents => _documents;

    public void Register(ImageDocumentWindow document)
    {
        if (_documents.Contains(document))
            return;

        _documents.Add(document);
        DocumentsChanged?.Invoke();
    }

    public void Unregister(ImageDocumentWindow document)
    {
        if (_documents.Remove(document))
        {
            DocumentsChanged?.Invoke();
        }
    }

    public void NotifyDocumentChanged()
    {
        DocumentsChanged?.Invoke();
    }

    public async Task OpenGrayscaleImagesAsync(Window owner)
    {
        await OpenImagesAsync(
            owner,
            "Select grayscale image files",
            [new FilePickerFileType("Grayscale images") { Patterns = ["*.raw", "*.png", "*.tif", "*.tiff"] }, FilePickerFileTypes.All],
            isColorImage: false);
    }

    public async Task OpenColorImagesAsync(Window owner)
    {
        await OpenImagesAsync(
            owner,
            "Select color image files",
            [new FilePickerFileType("Color images") { Patterns = ["*.png", "*.jpg", "*.jpeg", "*.tif", "*.tiff"] }, FilePickerFileTypes.All],
            isColorImage: true);
    }

    public void Activate(ImageDocumentWindow? document)
    {
        if (document is null)
            return;

        if (document.WindowState == WindowState.Minimized)
        {
            document.WindowState = WindowState.Normal;
        }

        document.Show();
        document.Activate();
    }

    public void Close(ImageDocumentWindow? document)
    {
        document?.Close();
    }

    private async Task OpenImagesAsync(
        Window owner,
        string title,
        IReadOnlyList<FilePickerFileType> fileTypes,
        bool isColorImage)
    {
        if (owner.StorageProvider is null)
            return;

        IReadOnlyList<IStorageFile> files = await owner.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = title,
            AllowMultiple = true,
            FileTypeFilter = fileTypes
        });

        foreach (IStorageFile file in files)
        {
            if (file.Path is null)
                continue;

            ImageDocumentWindow document = new(this);
            document.LoadDocument(file.Path.LocalPath, isColorImage);
            document.Show(owner);
        }
    }
}

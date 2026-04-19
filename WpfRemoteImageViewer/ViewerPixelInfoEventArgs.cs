namespace WpfRemoteImageViewer;

public sealed class ViewerPixelInfoEventArgs : EventArgs
{
    public ViewerPixelInfoEventArgs(string text)
    {
        Text = text;
    }

    public string Text { get; }
}

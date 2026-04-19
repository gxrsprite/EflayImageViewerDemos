using System.Text.Json;

namespace AvaloniaMemoryImageViewer;

public sealed class ViewerAppSettings
{
    public bool EnableDebugPngDump { get; set; }
}

internal static class ViewerAppSettingsStore
{
    public static ViewerAppSettings Current { get; private set; } = new();

    public static void Load(string? filePath = null)
    {
        string settingsPath = string.IsNullOrWhiteSpace(filePath)
            ? Path.Combine(AppContext.BaseDirectory, "viewer.settings.json")
            : filePath;

        if (!File.Exists(settingsPath))
        {
            Current = new ViewerAppSettings();
            return;
        }

        ViewerAppSettings? settings = JsonSerializer.Deserialize(
            File.ReadAllText(settingsPath),
            ViewerJsonSerializerContext.Default.ViewerAppSettings);

        Current = settings ?? new ViewerAppSettings();
    }
}

using System.Text.Json;
using System.Text.Json.Serialization;

namespace AvaloniaMemoryImageViewer;

public static class ViewerJson
{
    public static readonly JsonSerializerOptions Options = CreateOptions();

    private static JsonSerializerOptions CreateOptions() => new(ViewerJsonSerializerContext.Default.Options)
    {
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true
    };
}

[JsonSourceGenerationOptions(
    PropertyNameCaseInsensitive = true,
    UseStringEnumConverter = true,
    WriteIndented = true)]
[JsonSerializable(typeof(ImageInfo))]
[JsonSerializable(typeof(ViewerAppSettings))]
internal partial class ViewerJsonSerializerContext : JsonSerializerContext
{
}

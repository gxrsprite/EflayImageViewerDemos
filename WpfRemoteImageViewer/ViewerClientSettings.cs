using System.IO;
using Newtonsoft.Json;

namespace WpfRemoteImageViewer;

public sealed class ViewerClientSettings
{
    private const string SettingsFileName = "viewer.settings.json";
    private const string DefaultBackendBaseUrl = "http://localhost:5000";

    private static readonly Lazy<ViewerClientSettings> LazyCurrent = new(Load);

    public static ViewerClientSettings Current => LazyCurrent.Value;

    public string BackendBaseUrl { get; init; } = DefaultBackendBaseUrl;

    private static ViewerClientSettings Load()
    {
        string settingsPath = Path.Combine(AppContext.BaseDirectory, SettingsFileName);
        if (!File.Exists(settingsPath))
            return new ViewerClientSettings();

        try
        {
            ViewerClientSettings? settings = JsonConvert.DeserializeObject<ViewerClientSettings>(File.ReadAllText(settingsPath));
            if (settings is null || string.IsNullOrWhiteSpace(settings.BackendBaseUrl))
                return new ViewerClientSettings();

            return new ViewerClientSettings
            {
                BackendBaseUrl = settings.BackendBaseUrl.TrimEnd('/')
            };
        }
        catch
        {
            return new ViewerClientSettings();
        }
    }
}

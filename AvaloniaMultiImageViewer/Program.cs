using Avalonia;

namespace AvaloniaMemoryImageViewer;

internal static class Program
{
    [STAThread]
    public static void Main(string[] args)
    {
        string logDirectory = Path.Combine(AppContext.BaseDirectory, "logs");
        AppLogger.Initialize(logDirectory);
        ViewerAppSettingsStore.Load();
        LogScope logger = AppLogger.ForContext(nameof(Program));

        AppDomain.CurrentDomain.UnhandledException += (_, eventArgs) =>
        {
            if (eventArgs.ExceptionObject is Exception ex)
            {
                logger.Fatal(ex, "Unhandled AppDomain exception");
            }
        };

        TaskScheduler.UnobservedTaskException += (_, eventArgs) =>
        {
            logger.Error(eventArgs.Exception, "Unobserved task exception");
            eventArgs.SetObserved();
        };

        try
        {
            logger.Information("Application starting");
            logger.Information("EnableDebugPngDump={EnableDebugPngDump}", ViewerAppSettingsStore.Current.EnableDebugPngDump);
            BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
        }
        catch (Exception ex)
        {
            logger.Fatal(ex, "Application startup failed");
            throw;
        }
        finally
        {
            AppLogger.Close();
        }
    }

    public static AppBuilder BuildAvaloniaApp()
    {
        return AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .WithInterFont()
            .LogToTrace();
    }
}

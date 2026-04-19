using System.Diagnostics;
using System.Globalization;
using System.Text;

namespace AvaloniaMemoryImageViewer;

internal static class AppLogger
{
    private static readonly object SyncRoot = new();
    private static string _logDirectory = Path.Combine(AppContext.BaseDirectory, "logs");

    public static void Initialize(string? logDirectory = null)
    {
        if (!string.IsNullOrWhiteSpace(logDirectory))
            _logDirectory = logDirectory;

        Directory.CreateDirectory(_logDirectory);
    }

    public static LogScope ForContext<T>()
    {
        return new LogScope(typeof(T).Name);
    }

    public static LogScope ForContext(string source)
    {
        return new LogScope(source);
    }

    public static void Close()
    {
    }

    internal static void Write(string level, string source, string message, Exception? exception = null)
    {
        string timestamp = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture);
        StringBuilder builder = new();
        builder.Append(timestamp)
            .Append(" [").Append(level).Append("] ")
            .Append(source)
            .Append(": ")
            .Append(message);

        if (exception is not null)
        {
            builder.AppendLine()
                .Append(exception);
        }

        string line = builder.ToString();
        Trace.WriteLine(line);
        Debug.WriteLine(line);

        string filePath = Path.Combine(_logDirectory, $"viewer-{DateTime.Now:yyyyMMdd}.log");
        lock (SyncRoot)
        {
            File.AppendAllText(filePath, line + Environment.NewLine, Encoding.UTF8);
        }
    }
}

internal sealed class LogScope
{
    private readonly string _source;

    public LogScope(string source)
    {
        _source = source;
    }

    public void Information(string message)
    {
        AppLogger.Write("INFO", _source, message);
    }

    public void Information(string template, params object?[] args)
    {
        AppLogger.Write("INFO", _source, FormatMessage(template, args));
    }

    public void Warning(string template, params object?[] args)
    {
        AppLogger.Write("WARN", _source, FormatMessage(template, args));
    }

    public void Error(Exception exception, string message)
    {
        AppLogger.Write("ERROR", _source, message, exception);
    }

    public void Error(Exception exception, string template, params object?[] args)
    {
        AppLogger.Write("ERROR", _source, FormatMessage(template, args), exception);
    }

    public void Fatal(Exception exception, string message)
    {
        AppLogger.Write("FATAL", _source, message, exception);
    }

    private static string FormatMessage(string template, object?[] args)
    {
        if (args.Length == 0)
            return template;

        string format = ConvertTemplateToFormat(template, args.Length);
        return string.Format(CultureInfo.InvariantCulture, format, args);
    }

    private static string ConvertTemplateToFormat(string template, int argCount)
    {
        StringBuilder builder = new();
        int index = 0;

        for (int i = 0; i < template.Length; i++)
        {
            char ch = template[i];
            if (ch == '{')
            {
                int closeIndex = template.IndexOf('}', i + 1);
                if (closeIndex > i)
                {
                    if (index < argCount)
                    {
                        builder.Append('{').Append(index).Append('}');
                        index++;
                    }
                    else
                    {
                        builder.Append(template, i, closeIndex - i + 1);
                    }

                    i = closeIndex;
                    continue;
                }
            }

            if (ch == '}')
                builder.Append("}}");
            else if (ch == '{')
                builder.Append("{{");
            else
                builder.Append(ch);
        }

        return builder.ToString();
    }
}

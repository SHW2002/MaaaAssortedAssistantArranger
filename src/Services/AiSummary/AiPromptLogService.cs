using System.IO;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Game_Daily_Routine_Launcher;

public sealed class AiPromptLogService
{
    private const int RetentionDays = 5;
    private const string FilePrefix = "aiprompt-";
    private const string LegacyFileName = "aiprompt.log";
    private const string TimestampFormat = "yyyyMMdd-HHmmss-fff";
    private const string TaskFileSuffix = "-tasks.log";
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() }
    };
    private readonly string _logDir;

    public AiPromptLogService() : this(RuntimeLogService.LogDirectory) { }

    internal AiPromptLogService(string logDir) => _logDir = logDir;

    internal async Task WriteAsync(
        IReadOnlyList<AiTaskSummaryInput> tasks, string summaryPrompt, CancellationToken cancellationToken = default)
    {
        if (tasks.Count == 0)
            return;

        Directory.CreateDirectory(_logDir);
        var filePath = Path.Combine(_logDir, $"{FilePrefix}{DateTime.Now.ToString(TimestampFormat)}-{Guid.NewGuid():N}{TaskFileSuffix}");
        var temporaryPath = filePath + ".tmp";
        try
        {
            var content = JsonSerializer.Serialize(new TaskPromptLog(summaryPrompt, tasks), JsonOptions);
            await File.WriteAllTextAsync(temporaryPath, content, Encoding.UTF8, cancellationToken);
            File.Move(temporaryPath, filePath);
        }
        finally
        {
            File.Delete(temporaryPath);
        }
        PruneExpiredPromptLogs();
    }

    public bool HasAvailablePromptLog() => GetLatestPromptLogPath() != null;

    internal async Task<IReadOnlyList<AiTaskSummaryInput>> ReadLatestTasksAsync(CancellationToken cancellationToken = default)
    {
        var filePath = GetLatestPromptLogPath();
        if (filePath is null || !File.Exists(filePath))
            return [];

        var content = await File.ReadAllTextAsync(filePath, Encoding.UTF8, cancellationToken);
        return JsonSerializer.Deserialize<TaskPromptLog>(content, JsonOptions)?.Tasks ?? [];
    }

    private string? GetLatestPromptLogPath()
    {
        if (!Directory.Exists(_logDir))
            return null;

        return Directory.EnumerateFiles(_logDir, $"{FilePrefix}*{TaskFileSuffix}")
            .OrderByDescending(GetLogTimestamp)
            .ThenByDescending(File.GetLastWriteTimeUtc)
            .FirstOrDefault();
    }

    private void PruneExpiredPromptLogs()
    {
        try
        {
            var cutoff = DateTime.Now.AddDays(-RetentionDays);
            var files = Directory.EnumerateFiles(_logDir, $"{FilePrefix}*.log")
                .Concat(Directory.EnumerateFiles(_logDir, LegacyFileName))
                .Where(path => GetLogTimestamp(path) < cutoff)
                .ToList();

            foreach (var path in files)
                File.Delete(path);
        }
        catch (Exception ex)
        {
            RuntimeLogService.WriteException("AI Prompt 日志清理失败", ex);
        }
    }

    private static DateTime GetLogTimestamp(string path)
    {
        var fileName = Path.GetFileNameWithoutExtension(path);
        if (fileName.StartsWith(FilePrefix, StringComparison.OrdinalIgnoreCase) &&
            fileName.Length >= FilePrefix.Length + TimestampFormat.Length)
        {
            var timestampText = fileName.Substring(FilePrefix.Length, TimestampFormat.Length);
            if (DateTime.TryParseExact(timestampText, TimestampFormat, null, System.Globalization.DateTimeStyles.None, out var timestamp))
                return timestamp;
        }

        return File.GetLastWriteTime(path);
    }

    private sealed record TaskPromptLog(string SummaryPrompt, IReadOnlyList<AiTaskSummaryInput> Tasks);
}

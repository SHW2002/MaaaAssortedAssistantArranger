using System.Globalization;
using System.IO;
using System.IO.Compression;
using Microsoft.Win32;

namespace Game_Daily_Routine_Launcher;

internal static partial class TaskSummaryLogReader
{
    public static LogEntryRecord[] Read(GameTaskConfig task, DateTime startedAt, DateTime finishedAt)
    {
        try
        {
            var id = task.Id?.ToLowerInvariant();
            if (id is not ("maa" or "maaend" or "march7th" or "genshin" or "ww"))
                return [];

            var path = task.LaunchMode == LaunchMode.Uri && id == "genshin"
                ? GetBetterGiExecutable(task.ToolPath) : task.ToolPath;
            if (string.IsNullOrWhiteSpace(path) || Path.GetDirectoryName(Path.GetFullPath(path)) is not { Length: > 0 } directory)
                return [];

            return id switch
            {
                "maa" => ReadMaa(directory, startedAt, finishedAt),
                "maaend" => ReadMaaEnd(directory, startedAt, finishedAt),
                "march7th" => ReadMarch7th(directory, startedAt, finishedAt),
                "genshin" => ReadBetterGi(directory, startedAt, finishedAt),
                "ww" => ReadOkWw(directory, startedAt, finishedAt),
                _ => []
            };
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException
            or System.Security.SecurityException)
        {
            RuntimeLogService.WriteException($"读取 {task.Name} 的本地任务日志失败", error);
            return [];
        }
    }

    private static string? GetBetterGiExecutable(string? uri)
    {
        if (uri?.StartsWith("bettergi:", StringComparison.OrdinalIgnoreCase) != true)
            return null;
        using var key = Registry.ClassesRoot.OpenSubKey(@"bettergi\shell\open\command");
        var command = (key?.GetValue(null) as string)?.TrimStart();
        if (string.IsNullOrWhiteSpace(command))
            return null;
        var end = command.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
        return end < 0 ? null : Environment.ExpandEnvironmentVariables(command[..(end + 4)].TrimStart('"'));
    }

    private static void ReadFile(string path, Action<string> accept)
    {
        if (!File.Exists(path))
            return;
        try
        {
            using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var gzip = path.EndsWith(".gz", StringComparison.OrdinalIgnoreCase)
                ? new GZipStream(file, CompressionMode.Decompress) : null;
            using var reader = new StreamReader(gzip is null ? file : gzip);
            while (reader.ReadLine() is { } line)
                accept(line);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            RuntimeLogService.WriteException($"读取本地任务日志 {Path.GetFileName(path)} 失败", error);
        }
    }

    private static bool TryReadTimestamp(ReadOnlySpan<char> timestamp, DateTime start, DateTime end, out DateTime at) =>
        DateTime.TryParseExact(timestamp, "yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture, DateTimeStyles.None, out at)
        && at >= start && at <= end;

    private static LogEntryRecord Outcome(DateTime at, string name, bool succeeded) =>
        new(at, $"{(succeeded ? "任务完成" : "任务失败")}：{name}");
}

using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;

namespace Game_Daily_Routine_Launcher;

internal static partial class TaskSummaryLogReader
{
    private static LogEntryRecord[] ReadMarch7th(string directory, DateTime start, DateTime end)
    {
        var logs = new List<LogEntryRecord>();
        for (var date = start.Date; date <= end.Date; date = date.AddDays(1))
        {
            var day = date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            ReadFile(Path.Combine(directory, "logs", $"{day}.log"), line =>
            {
                const string marker = " | INFO | ";
                if (line.Length < 23 + marker.Length ||
                    !line.AsSpan(23).StartsWith(marker, StringComparison.Ordinal) ||
                    !TryReadTimestamp(line[..23].Replace(',', '.'), start, end, out var at))
                    return;
                var message = line[(23 + marker.Length)..].Trim();
                if (message == "已领取委托奖励")
                    logs.Add(Outcome(at, "领取委托奖励", true));
                else if (March7thSettlement().IsMatch(message))
                    logs.Add(Outcome(at, "体力副本结算", true));
            });
        }
        return logs.ToArray();
    }

    private static LogEntryRecord[] ReadBetterGi(string directory, DateTime start, DateTime end)
    {
        var logs = new List<LogEntryRecord>();
        var domain = new HashSet<string>(StringComparer.Ordinal);
        for (var date = start.Date; date <= end.Date; date = date.AddDays(1))
        {
            var timestamp = DateTime.MinValue;
            var day = date.ToString("yyyyMMdd", CultureInfo.InvariantCulture);
            var path = Path.Combine(directory, "log", $"better-genshin-impact{day}.log");
            ReadFile(path, line =>
            {
                if (line.Length == 0)
                    return;
                if (line[0] == '[')
                {
                    timestamp = line.Length >= 19 && !line.Contains("] [DBG]", StringComparison.Ordinal) &&
                        TimeSpan.TryParseExact(line.AsSpan(1, 12), @"hh\:mm\:ss\.fff", CultureInfo.InvariantCulture, out var time)
                        ? date + time : DateTime.MinValue;
                    return;
                }
                if (timestamp < start || timestamp > end)
                    return;
                var commission = BetterGiCommission().Match(line);
                if (commission.Success)
                {
                    logs.Add(Outcome(timestamp, commission.Groups[1].Value, commission.Groups[2].Value == "执行成功"));
                }
                else if (line.Contains("检查每日奖励结果：\"未领取\"", StringComparison.Ordinal))
                {
                    logs.Add(Outcome(timestamp, "领取每日奖励", false));
                }
                else if (line.Contains("购买商店物品完成", StringComparison.Ordinal) &&
                    line.StartsWith("领取尘歌壶奖励", StringComparison.Ordinal))
                {
                    logs.Add(Outcome(timestamp, "尘歌壶商店购买", true));
                }
                else if (line.StartsWith("自动秘境", StringComparison.Ordinal) &&
                    (line.Contains("角色死亡", StringComparison.Ordinal) || line.Contains("挑战成功", StringComparison.Ordinal)) &&
                    domain.Add(line))
                {
                    logs.Add(new(timestamp, line));
                }
            });
        }
        return logs.ToArray();
    }

    private static LogEntryRecord[] ReadOkWw(string directory, DateTime start, DateTime end)
    {
        var logs = new List<LogEntryRecord>();
        var path = Path.Combine(directory, "data", "apps", "ok-ww", "working", "logs", "ok-script.log");
        ReadFile(path, line =>
        {
            const string marker = " TaskExecutor DailyTask:";
            var index = line.IndexOf(marker, StringComparison.Ordinal);
            if (index < 23 || !TryReadTimestamp(line[..23].Replace(',', '.'), start, end, out var at))
                return;
            var name = line[(index + marker.Length)..].Trim();
            if (name is "每周乐园任务已完成" or "每日任务已完成")
                logs.Add(Outcome(at, name[..^3], true));
        });
        return logs.ToArray();
    }

    [GeneratedRegex("委托 \"([^\"\\r\\n]+)\" (执行成功|重试 \\d+ 次后仍未完成)")]
    private static partial Regex BetterGiCommission();

    [GeneratedRegex(@"^已结算 [1-9]\d* 次$")]
    private static partial Regex March7thSettlement();
}

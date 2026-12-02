using System.IO;
using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Game_Daily_Routine_Launcher;

internal static partial class TaskSummaryLogReader
{
    private static LogEntryRecord[] ReadMaa(string directory, DateTime start, DateTime end)
    {
        var logs = new List<LogEntryRecord>();
        ReadFile(Path.Combine(directory, "debug", "gui.log"), line =>
        {
            if (!line.Contains("[TaskQueueViewModel]", StringComparison.Ordinal))
                return;
            if (line.Length > 24 && line.EndsWith("任务已全部完成！", StringComparison.Ordinal) &&
                TryReadTimestamp(line.AsSpan(1, 23), start, end, out var completedAt))
            {
                logs.Add(new(completedAt, "任务已全部完成！"));
                return;
            }
            var match = MaaResult().Match(line);
            if (match.Success && TryReadTimestamp(match.Groups[1].ValueSpan, start, end, out var at) &&
                match.Groups[3].Value.Trim() is { Length: > 0 } name && name is not ("开始唤醒" or "启动游戏"))
            {
                logs.Add(Outcome(at, name, match.Groups[2].Value == "完成"));
            }
        });
        return logs.ToArray();
    }

    private static LogEntryRecord[] ReadMaaEnd(string directory, DateTime start, DateTime end)
    {
        var debug = Path.Combine(directory, "debug");
        if (!Directory.Exists(debug))
            return [];
        var logs = new List<LogEntryRecord>();
        var finished = new HashSet<(long Id, string Name)>();
        var skipped = false;
        long? active = null;
        var firstArchive = start.ToString("yyyy.MM.dd-HH.mm.ss", CultureInfo.InvariantCulture);
        var archives = Directory.EnumerateFiles(debug, "maafw.bak.*.log.gz")
            .Where(path => MaaEndArchiveTimestamp().Match(Path.GetFileName(path)) is { Success: true } match &&
                string.CompareOrdinal(match.Groups[1].Value, firstArchive) >= 0)
            .OrderBy(path => path, StringComparer.Ordinal);
        foreach (var path in archives.Append(Path.Combine(debug, "maafw.log")))
        {
            ReadFile(path, line =>
            {
                if (line.Length < 24 || !line.Contains("!!!OnEventNotify!!!", StringComparison.Ordinal) ||
                    !TryReadTimestamp(line.AsSpan(1, 23), start, end, out var at))
                    return;
                if (active is not null && line.Contains("\"focus\"", StringComparison.Ordinal) &&
                    line.Contains("根据执行周期跳过任务", StringComparison.Ordinal))
                    skipped = true;
                var match = MaaEndResult().Match(line);
                if (!match.Success)
                    return;

                try
                {
                    using var json = JsonDocument.Parse(match.Groups[2].Value);
                    var data = json.RootElement;
                    if (!data.TryGetProperty("entry", out var entry) || entry.ValueKind != JsonValueKind.String ||
                        entry.GetString() is not { Length: > 0 } name ||
                        name is "MXU_KILLPROC" or "MaaTaskerPostStop" || name.StartsWith("GameLauncher", StringComparison.Ordinal) ||
                        !data.TryGetProperty("task_id", out var runtimeId) || runtimeId.ValueKind != JsonValueKind.Number ||
                        !runtimeId.TryGetInt64(out var id))
                        return;

                    var task = (id, name);
                    if (match.Groups[1].Value == "Starting")
                    {
                        if (active != id && !finished.Contains(task))
                        {
                            active = id;
                            skipped = false;
                        }
                    }
                    else if (finished.Add(task))
                    {
                        bool cancelled = data.TryGetProperty("reason", out var reason) && reason.ValueEquals("cancelled");
                        if (!(skipped && active == id && !cancelled && match.Groups[1].Value == "Succeeded"))
                            logs.Add(Outcome(at, MaaEndName(name), match.Groups[1].Value == "Succeeded" && !cancelled));
                        if (active == id)
                            active = null;
                    }
                }
                catch (JsonException)
                {
                    // MXU may truncate a diagnostic line while the log is being rotated.
                }
            });
        }
        return logs.ToArray();
    }

    private static string MaaEndName(string entry) => entry switch
    {
        "VisitFriendsMain" => "拜访好友",
        "DijiangRewards" => "基建任务",
        "CreditShoppingMain" => "信用点购物",
        "DeliveryJobsMain" => "转交委托",
        "OutpostTradingSchedule" => "据点交易",
        "AutoStockStapleSchedule" => "购买稳定物资",
        "AutoSellMain" => "售卖弹性物资",
        "AutoStockpileMain" => "自动囤货",
        "ProtocolSpaceSchedule" => "协议空间",
        "DailyRewardStart" => "日常奖励领取",
        "EnvironmentMonitoringMain" => "环境监测",
        "AutoCollectSchedule" => "自动采集",
        _ => entry
    };

    [GeneratedRegex(@"^\[([^\]]+)\].*?<\d+>\s+(完成|失败)任务[:：]\s*(.+)$")]
    private static partial Regex MaaResult();

    [GeneratedRegex(@"\[msg=Tasker\.Task\.(Starting|Succeeded|Failed)\] \[details=(\{.*\})\]\s*$")]
    private static partial Regex MaaEndResult();

    [GeneratedRegex(@"^maafw\.bak\.(\d{4}\.\d{2}\.\d{2}-\d{2}\.\d{2}\.\d{2})")]
    private static partial Regex MaaEndArchiveTimestamp();
}

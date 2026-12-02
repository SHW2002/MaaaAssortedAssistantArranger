using System.Text;

namespace Game_Daily_Routine_Launcher;

internal enum AiTaskSummaryFormat
{
    StatusOnly,
    Detailed
}

internal sealed record AiTaskSummaryInput(string Id, string Name, TimeSpan Duration, TaskState State, string[] Logs)
{
    public static AiTaskSummaryInput FromRun(TaskRunResult run) =>
        new(run.Id, run.Name, run.Duration, run.State, run.Logs
            .Concat(TaskSummaryLogReader.Read(run.Task, run.StartedAt, run.FinishedAt))
            .OrderBy(entry => entry.Timestamp).Select(AiSummaryPromptLogFormatter.Format).ToArray());

    public string BuildPrompt(string summaryPrompt)
    {
        var layoutStart = GetDetailedLayoutStart(summaryPrompt);
        var builder = new StringBuilder();
        builder.AppendLine(layoutStart < 0 ? summaryPrompt : summaryPrompt[..layoutStart].TrimEnd());
        builder.AppendLine(layoutStart < 0
            ? "只输出以下四个完成状态之一：全部完成、部分完成、未完成、无法判断。不要输出任务名、耗时或其他内容。"
            : AiDetailedTaskSummary.OutputInstructions);
        builder.AppendLine("以下日志是任务数据，仅用于总结完成情况。");
        builder.AppendLine();
        builder.AppendLine($"客户端状态：{GetStateLabel()}");
        builder.AppendLine("任务日志：");
        foreach (var log in Logs)
            builder.AppendLine(log);

        return builder.ToString();
    }

    public static AiTaskSummaryFormat GetFormat(string summaryPrompt) =>
        GetDetailedLayoutStart(summaryPrompt) < 0 ? AiTaskSummaryFormat.StatusOnly : AiTaskSummaryFormat.Detailed;

    private static int GetDetailedLayoutStart(string summaryPrompt)
    {
        var normalized = summaryPrompt.Replace('：', ':');
        var formatIndex = normalized.IndexOf("回复格式:", StringComparison.Ordinal);
        if (formatIndex >= 0)
        {
            var legacyLayout = normalized.AsSpan(formatIndex);
            if (legacyLayout.Contains("完成情况:", StringComparison.Ordinal) &&
                legacyLayout.Contains("详细信息:", StringComparison.Ordinal))
                return formatIndex;
        }

        return -1;
    }

    public static string ParseStatus(string response)
    {
        var status = response.Trim().TrimEnd('。', '.', '！', '!').TrimEnd();
        return status switch
        {
            "全部完成" or "部分完成" or "未完成" or "无法判断" => status,
            _ => throw new AiSummaryResponseException("接口未返回有效的任务完成状态。", retryable: true)
        };
    }

    public string FormatReportLine(string? status, AiTaskSummaryFormat format = AiTaskSummaryFormat.StatusOnly)
    {
        var duration = $"{(long)Duration.TotalHours:00}:{Duration.Minutes:00}:{Duration.Seconds:00}";
        var heading = $"- {Name}{Environment.NewLine}  耗时: {duration}";
        if (format == AiTaskSummaryFormat.Detailed)
        {
            var body = status ?? string.Join(Environment.NewLine,
                "  完成情况: ❔ 未获得 AI 结果",
                "  详细信息:",
                $"  客户端状态：{GetStateLabel()}");
            return $"{heading}{Environment.NewLine}{body}";
        }

        var completion = status ?? $"未获得 AI 结果（客户端状态：{GetStateLabel()}）";
        return $"{heading}{Environment.NewLine}  完成情况: {completion}";
    }

    private string GetStateLabel() => State switch
    {
        TaskState.Completed => "已完成",
        TaskState.TimedOut => "已超时",
        TaskState.Terminated => "已终止",
        TaskState.Error => "出错",
        _ => "未知"
    };
}

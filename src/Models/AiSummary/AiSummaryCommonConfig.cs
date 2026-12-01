namespace Game_Daily_Routine_Launcher;

public class AiSummaryCommonConfig
{
    public const string DefaultSystemPrompt = "你是一个有用的AI助手。";
    public const string DefaultSummaryPrompt = "根据这一项任务的客户端状态和日志，判断任务内容的实际完成情况。客户端结束任务流程本身不能证明助手完成了全部事项，证据不足时应选择无法判断。";
    private const string LegacyDefaultSummaryPrompt = "你需要根据下面的运行日志，简单总结每条任务完成情况。\n请使用简洁中文输出，逐条列出任务结论。每条任务须分析任务内容, 说明是完美完成还是有未完成的项.";

    public string SystemPrompt { get; set; } = DefaultSystemPrompt;

    public string SummaryPrompt { get; set; } = DefaultSummaryPrompt;

    public double Temperature { get; set; } = 1.0;

    public int TimeoutSeconds { get; set; } = 800;

    public bool Stream { get; set; } = true;

    internal static string ResolveSummaryPrompt(string? prompt)
    {
        var trimmed = prompt?.Trim();
        return string.IsNullOrEmpty(trimmed) || trimmed.ReplaceLineEndings("\n") == LegacyDefaultSummaryPrompt
            ? DefaultSummaryPrompt
            : trimmed;
    }
}

namespace Game_Daily_Routine_Launcher;

public partial class MainViewModel
{
    private Task<string> GenerateAiSummaryInBackgroundAsync(AiSummaryConfig config, string prompt, int timeoutSeconds) =>
        Task.Run(() => _aiSummaryService.GenerateWithRetryAsync(config, prompt, timeoutSeconds,
            (retry, ex) => LogAiSummaryRetry("AI 总结测试", retry, ex)));

    private Task<(string Report, int ResultCount)> GenerateTaskSummaryReportAsync(
        AiSummaryConfig config, IReadOnlyList<AiTaskSummaryInput> tasks, int timeoutSeconds) =>
        Task.Run(() => _aiSummaryService.GenerateTaskReportAsync(config, tasks, timeoutSeconds,
            (task, retry, ex) => LogAiSummaryRetry($"AI 总结（{task.Name}）", retry, ex),
            (task, ex) =>
            {
                var reason = ex is OperationCanceledException
                    ? $"服务器 {timeoutSeconds} 秒内未回应。"
                    : ex.Message.Trim();
                AddLog($"AI 总结（{task.Name}）未获得结果：{reason}", pushWebhook: false);
            }));

    private void LogAiSummaryRetry(string requestName, int retry, Exception ex)
    {
        AddLog($"{requestName}请求失败，将在 {AiSummaryRetryPolicy.DelaySeconds} 秒后重试（{retry}/{AiSummaryRetryPolicy.RetryCount}）：{ex.Message.Trim()}",
            pushWebhook: false);
    }
}

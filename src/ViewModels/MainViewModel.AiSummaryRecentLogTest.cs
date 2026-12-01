using CommunityToolkit.Mvvm.Input;

namespace Game_Daily_Routine_Launcher;

public partial class MainViewModel
{
    [RelayCommand]
    private async Task TestAiSummaryWithRecentLogAsync()
    {
        if (IsTestingAiSummary || !CanRunRecentAiSummaryTest)
            return;

        if (!ShouldGenerateAiSummary(respectOnlyOnAutoRun: false))
        {
            AiSummaryTestStatus = "测试失败：AI 智能总结未启用或当前平台不受支持。";
            AddLog("AI 智能总结未启用或当前平台不受支持。");
            return;
        }

        IsTestingAiSummary = true;
        AiSummaryTestStatus = "正在读取最近日志并等待服务器回应...";

        try
        {
            var tasks = await _aiPromptLogService.ReadLatestTasksAsync();
            if (tasks.Count == 0)
            {
                AiSummaryTestStatus = "测试失败：没有可用的任务提示日志。";
                AddLog("AI 最近日志测试失败：没有可用的任务提示日志。");
                return;
            }

            var config = BuildAiSummaryConfig();
            var timeoutSeconds = config.Provider == AiSummaryProviderType.Local ? config.Common.TimeoutSeconds : 60;
            var (report, resultCount) = await GenerateTaskSummaryReportAsync(config, tasks, timeoutSeconds);
            AiSummaryTestStatus = $"测试完成：{resultCount}/{tasks.Count} 个任务获得 AI 结果。";
            await LogFinalAiSummaryAsync($"AI 最近日志测试结果：\n{report}");
        }
        catch (Exception ex)
        {
            AiSummaryTestStatus = $"测试失败：{ex.Message}";
            AddLog($"AI 最近日志测试失败：{ex.Message}");
        }
        finally
        {
            IsTestingAiSummary = false;
            RefreshRecentAiSummaryPromptLogAvailability();
        }
    }

    private void RefreshRecentAiSummaryPromptLogAvailability()
    {
        HasRecentAiSummaryPromptLog = _aiPromptLogService.HasAvailablePromptLog();
    }
}

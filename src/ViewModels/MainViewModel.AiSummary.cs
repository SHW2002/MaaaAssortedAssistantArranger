using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Game_Daily_Routine_Launcher;

public partial class MainViewModel
{
    [ObservableProperty]
    private bool _isTestingAiSummary;

    [ObservableProperty]
    private string _aiSummaryTestStatus = string.Empty;

    [RelayCommand]
    private async Task TestAiSummaryAsync()
    {
        if (IsTestingAiSummary)
            return;

        if (!ShouldGenerateAiSummary(respectOnlyOnAutoRun: false))
        {
            AiSummaryTestStatus = "测试失败：AI 智能总结未启用或当前平台不受支持。";
            AddLog("AI 智能总结未启用或当前平台不受支持。");
            return;
        }

        IsTestingAiSummary = true;
        AiSummaryTestStatus = "等待服务器回应...";

        try
        {
            var config = BuildAiSummaryConfig();
            var prompt = "请用一句话确认当前 AI 总结接口是否可用。";
            var requestBody = _aiSummaryService.BuildRequestBodyJson(config, prompt);
            AddLog($"测试内容已发送: {prompt}");
            AddLog($"AI 测试请求体:\n{requestBody}");

            var summary = await GenerateAiSummaryInBackgroundAsync(config, prompt, 60);
            if (string.IsNullOrWhiteSpace(summary))
            {
                AiSummaryTestStatus = "测试成功：服务器已回应，但未返回内容。";
                AddLog("AI 测试完成，但未返回内容。");
                return;
            }

            AiSummaryTestStatus = "测试成功：服务器已回应。";
            AddLog($"AI 测试结果：{summary.Trim()}");
        }
        catch (OperationCanceledException)
        {
            AiSummaryTestStatus = "测试超时：服务器 60 秒内未回应。";
            AddLog("AI 测试超时：服务器 60 秒内未回应。");
        }
        catch (Exception ex)
        {
            AiSummaryTestStatus = $"测试失败：{ex.Message}";
            AddLog($"AI 测试失败：{ex.Message}");
        }
        finally
        {
            IsTestingAiSummary = false;
        }
    }

    private async Task GenerateAndLogAiSummaryAsync(bool isAutoRunExecution, IReadOnlyList<TaskRunResult> runs)
    {
        var skipReason = GetAiSummarySkipReason(isAutoRunExecution);
        if (skipReason != null)
        {
            AddLog(skipReason, pushWebhook: false);
            return;
        }

        if (runs.Count == 0)
            return;

        var config = BuildAiSummaryConfig();
        var tasks = await Task.Run(() => runs.Select(AiTaskSummaryInput.FromRun).ToArray());
        try
        {
            await _aiPromptLogService.WriteAsync(tasks, config.Common.SummaryPrompt);
            RefreshRecentAiSummaryPromptLogAvailability();
        }
        catch (Exception ex)
        {
            AddLog($"AI 总结提示日志保存失败：{ex.Message}", pushWebhook: false);
        }

        try
        {
            var (report, _) = await GenerateTaskSummaryReportAsync(config, tasks, config.Common.TimeoutSeconds);
            await LogFinalAiSummaryAsync($"AI总结：\n{report}");
        }
        catch (OperationCanceledException) when (_isCleaningUp)
        {
        }
    }

    private AiSummaryConfig BuildAiSummaryConfig()
    {
        return new AiSummaryConfig
        {
            Provider = AiSummaryEnabled ? SelectedAiSummaryProvider : AiSummaryProviderType.Off,
            LocalModelFileName = SelectedLocalAiModel ?? string.Empty,
            Common = new AiSummaryCommonConfig
            {
                SystemPrompt = AiSystemPrompt,
                SummaryPrompt = AiSummaryCommonConfig.ResolveSummaryPrompt(AiSummaryPrompt),
                Temperature = AiTemperature,
                TimeoutSeconds = Math.Max(AiTimeoutSeconds, 1),
                Stream = AiStream
            },
            ZhipuAi = new ZhipuAiSummaryConfig
            {
                ApiKey = ZhipuApiKey,
                ApiUrl = ZhipuApiUrl,
                Model = ZhipuModel,
                ThinkingEnabled = ZhipuThinkingEnabled,
                Proxy = BuildProxyConfig(
                    ZhipuProxyEnabled,
                    ZhipuProxyUrl,
                    ZhipuProxyUsername,
                    ZhipuProxyPassword)
            },
            ChatGpt = new ChatGptAiSummaryConfig
            {
                ApiKey = ChatGptApiKey,
                ApiUrl = ChatGptApiUrl,
                Model = ChatGptModel,
                Proxy = BuildProxyConfig(
                    ChatGptProxyEnabled,
                    ChatGptProxyUrl,
                    ChatGptProxyUsername,
                    ChatGptProxyPassword)
            },
            DeepSeek = new DeepSeekAiSummaryConfig
            {
                ApiKey = DeepSeekApiKey,
                ApiUrl = DeepSeekApiUrl,
                Model = DeepSeekModel,
                Proxy = BuildProxyConfig(
                    DeepSeekProxyEnabled,
                    DeepSeekProxyUrl,
                    DeepSeekProxyUsername,
                    DeepSeekProxyPassword)
            }
        };
    }

    private static AiSummaryProxyConfig BuildProxyConfig(
        bool enabled,
        string url,
        string username,
        string password)
    {
        return new AiSummaryProxyConfig
        {
            Enabled = enabled,
            Url = url,
            Username = username,
            Password = password
        };
    }

    private bool ShouldGenerateAiSummary(bool respectOnlyOnAutoRun = true) =>
        GetAiSummarySkipReason(!respectOnlyOnAutoRun || App.IsAutoRun) == null;

    private string? GetAiSummarySkipReason(bool isAutoRunExecution)
    {
        if (!AiSummaryEnabled)
            return "AI 智能总结未启用。";

        if (AiSummaryOnlyOnAutoRun && !isAutoRunExecution)
            return "AI 智能总结已设置为仅在自动运行时生效，本次手动任务链不生成总结。";

        if (!_aiSummaryService.CanGenerate(BuildAiSummaryConfig()))
            return "AI 智能总结当前平台不受支持。";

        return null;
    }
}

namespace Game_Daily_Routine_Launcher;

public sealed class AiSummaryService
{
    private readonly IReadOnlyDictionary<AiSummaryProviderType, IAiSummaryProvider> _providers;
    private readonly SemaphoreSlim _requestGate = new(1, 1);
    private readonly CancellationTokenSource _shutdown = new();

    public AiSummaryService() : this(new Dictionary<AiSummaryProviderType, IAiSummaryProvider>
    {
        [AiSummaryProviderType.ZhipuAi] = new ZhipuAiSummaryProvider(),
        [AiSummaryProviderType.ChatGpt] = new ChatGptAiSummaryProvider(),
        [AiSummaryProviderType.DeepSeek] = new DeepSeekAiSummaryProvider(),
        [AiSummaryProviderType.Local] = new LocalAiSummaryProvider(AppContext.BaseDirectory)
    })
    {
    }

    internal AiSummaryService(IReadOnlyDictionary<AiSummaryProviderType, IAiSummaryProvider> providers)
    {
        _providers = providers;
    }

    public bool CanGenerate(AiSummaryConfig config)
    {
        return config.Provider != AiSummaryProviderType.Off &&
               _providers.ContainsKey(config.Provider);
    }

    private async Task<string> GenerateAsync(
        AiSummaryConfig config, string prompt, AiTaskSummaryFormat? format, CancellationToken cancellationToken)
    {
        if (config.Provider == AiSummaryProviderType.Off)
            return string.Empty;

        if (!_providers.TryGetValue(config.Provider, out var provider))
            throw new NotSupportedException($"不支持的AI总结平台：{config.Provider}");

        return provider is LocalAiSummaryProvider local
            ? await local.GenerateAsync(config, prompt, format, cancellationToken)
            : await provider.GenerateAsync(config, prompt, cancellationToken);
    }

    internal Task<string> GenerateWithRetryAsync(
        AiSummaryConfig config, string prompt, int timeoutSeconds, Action<int, Exception> onRetry) =>
        RunExclusiveAsync(config, () => RequestWithRetryAsync(config, prompt, timeoutSeconds, onRetry, format: null));

    private Task<string> RequestWithRetryAsync(
        AiSummaryConfig config, string prompt, int timeoutSeconds, Action<int, Exception> onRetry, AiTaskSummaryFormat? format,
        IReadOnlyList<string>? taskLogs = null)
    {
        var cancellationToken = _shutdown.Token;
        return AiSummaryRetryPolicy.ExecuteAsync(async ct =>
        {
            var response = await GenerateAsync(config, prompt, format, ct);
            return format switch
            {
                AiTaskSummaryFormat.StatusOnly => AiTaskSummaryInput.ParseStatus(response),
                AiTaskSummaryFormat.Detailed => AiDetailedTaskSummary.ParseAndFormat(response, taskLogs),
                _ => response
            };
        }, timeoutSeconds, onRetry, delay => Task.Delay(delay, cancellationToken), cancellationToken);
    }

    private async Task<T> RunExclusiveAsync<T>(AiSummaryConfig config, Func<Task<T>> run)
    {
        await _requestGate.WaitAsync(_shutdown.Token);
        try
        {
            try
            {
                return await run();
            }
            finally
            {
                if (_providers.TryGetValue(config.Provider, out var provider) && provider is LocalAiSummaryProvider local)
                    await local.StopAsync();
            }
        }
        finally
        {
            _requestGate.Release();
        }
    }

    internal Task<(string Report, int ResultCount)> GenerateTaskReportAsync(
        AiSummaryConfig config, IReadOnlyList<AiTaskSummaryInput> tasks, int timeoutSeconds,
        Action<AiTaskSummaryInput, int, Exception> onRetry, Action<AiTaskSummaryInput, Exception> onFailure) =>
        RunExclusiveAsync(config, () => GenerateTaskReportCoreAsync(config, tasks, timeoutSeconds, onRetry, onFailure));

    private async Task<(string Report, int ResultCount)> GenerateTaskReportCoreAsync(
        AiSummaryConfig config, IReadOnlyList<AiTaskSummaryInput> tasks, int timeoutSeconds,
        Action<AiTaskSummaryInput, int, Exception> onRetry, Action<AiTaskSummaryInput, Exception> onFailure)
    {
        var lines = new List<string>(tasks.Count);
        var resultCount = 0;
        var format = AiTaskSummaryInput.GetFormat(config.Common.SummaryPrompt);
        foreach (var task in tasks)
        {
            string? status = null;
            try
            {
                var prompt = task.BuildPrompt(config.Common.SummaryPrompt);
                status = await RequestWithRetryAsync(config, prompt, timeoutSeconds,
                    (retry, ex) => onRetry(task, retry, ex), format, task.Logs);
                resultCount++;
            }
            catch (Exception ex) when (!_shutdown.IsCancellationRequested)
            {
                onFailure(task, ex);
                if (format == AiTaskSummaryFormat.Detailed)
                    status = AiDetailedTaskSummary.FormatFromLogs(task.Logs);
            }

            lines.Add(task.FormatReportLine(status, format));
        }

        return (string.Join(Environment.NewLine, lines), resultCount);
    }

    internal async Task StopAsync()
    {
        await _shutdown.CancelAsync();
        await _requestGate.WaitAsync();
        _requestGate.Release();
    }

    public string BuildRequestBodyJson(AiSummaryConfig config, string prompt)
    {
        if (config.Provider == AiSummaryProviderType.Off)
            return string.Empty;

        if (!_providers.TryGetValue(config.Provider, out var provider))
            throw new NotSupportedException($"不支持的AI总结平台：{config.Provider}");

        return provider.BuildRequestBodyJson(config, prompt);
    }
}

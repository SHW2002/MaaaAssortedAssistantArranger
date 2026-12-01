namespace Game_Daily_Routine_Launcher;

internal sealed class LocalAiSummaryProvider(string installDirectory) : IAiSummaryProvider
{
    private const string StatusGrammar = """root ::= "全部完成" | "部分完成" | "未完成" | "无法判断" """;
    private LocalAiServer? _server;

    public AiSummaryProviderType ProviderType => AiSummaryProviderType.Local;

    public string BuildRequestBodyJson(AiSummaryConfig config, string prompt) =>
        AiSummaryHttpRequest.Serialize(BuildPayload(config, prompt, format: null));

    public Task<string> GenerateAsync(AiSummaryConfig config, string prompt, CancellationToken cancellationToken = default) =>
        GenerateAsync(config, prompt, format: null, cancellationToken);

    public async Task<string> GenerateAsync(
        AiSummaryConfig config, string prompt, AiTaskSummaryFormat? format, CancellationToken cancellationToken)
    {
        if (_server is not { IsRunning: true })
        {
            await StopAsync();
            var modelPath = LocalAiModelCatalog.ResolveModelPath(installDirectory, config.LocalModelFileName);
            _server = await LocalAiServer.StartAsync(LocalAiModelCatalog.GetServerPath(installDirectory), modelPath, cancellationToken);
        }

        return await AiSummaryHttpRequest.SendAsync(_server.Client, new Uri(_server.Endpoint, "v1/chat/completions").AbsoluteUri,
            apiKey: null, BuildPayload(config, prompt, format), config.Common.Stream, "本地 AI", cancellationToken);
    }

    public async ValueTask StopAsync()
    {
        var server = _server;
        _server = null;
        if (server is not null)
            await server.DisposeAsync();
    }

    private static Dictionary<string, object> BuildPayload(AiSummaryConfig config, string prompt, AiTaskSummaryFormat? format)
    {
        var payload = new Dictionary<string, object>
        {
            ["messages"] = new[] { new { role = "user", content = prompt } },
            ["temperature"] = 0d,
            ["stream"] = config.Common.Stream,
            ["max_tokens"] = format == AiTaskSummaryFormat.Detailed ? 2048 : 64
        };
        if (format is not null)
            payload["grammar"] = format == AiTaskSummaryFormat.Detailed ? AiDetailedTaskSummary.Grammar : StatusGrammar;
        return payload;
    }
}

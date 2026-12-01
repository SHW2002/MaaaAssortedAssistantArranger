namespace Game_Daily_Routine_Launcher;

public abstract class OpenAiCompatibleAiSummaryProvider : IAiSummaryProvider
{
    public abstract AiSummaryProviderType ProviderType { get; }

    protected abstract string ProviderDisplayName { get; }

    public string BuildRequestBodyJson(AiSummaryConfig config, string prompt) =>
        AiSummaryHttpRequest.Serialize(BuildPayload(config, prompt));

    public async Task<string> GenerateAsync(AiSummaryConfig config, string prompt, CancellationToken cancellationToken = default)
    {
        var providerConfig = GetProviderConfig(config);
        ValidateConfig(providerConfig);
        var apiUrl = AiSummaryEndpointResolver.Resolve(ProviderType, providerConfig.ApiUrl);
        using var client = AiSummaryHttpClientFactory.Create(providerConfig.Proxy);
        return await AiSummaryHttpRequest.SendAsync(client, apiUrl, providerConfig.ApiKey, BuildPayload(config, prompt),
            config.Common.Stream, ProviderDisplayName, cancellationToken);
    }

    protected virtual Dictionary<string, object> BuildPayload(AiSummaryConfig config, string prompt)
    {
        var providerConfig = GetProviderConfig(config);
        return new Dictionary<string, object>
        {
            ["model"] = providerConfig.Model,
            ["messages"] = new[]
            {
                new { role = "system", content = config.Common.SystemPrompt },
                new { role = "user", content = prompt }
            },
            ["temperature"] = config.Common.Temperature,
            ["stream"] = config.Common.Stream
        };
    }

    protected abstract AiSummaryProviderConfig GetProviderConfig(AiSummaryConfig config);

    private void ValidateConfig(AiSummaryProviderConfig config)
    {
        if (string.IsNullOrWhiteSpace(config.ApiKey))
            throw new InvalidOperationException($"未配置{ProviderDisplayName} API Key。");

        if (string.IsNullOrWhiteSpace(config.ApiUrl))
            throw new InvalidOperationException($"未配置{ProviderDisplayName}接口地址。");

        if (string.IsNullOrWhiteSpace(config.Model))
            throw new InvalidOperationException($"未配置{ProviderDisplayName}模型。");
    }
}

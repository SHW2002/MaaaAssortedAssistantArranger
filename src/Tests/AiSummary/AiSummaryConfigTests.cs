using Game_Daily_Routine_Launcher;
using System.Text.Json;

namespace Game_Daily_Routine_Launcher.Tests;

public sealed class AiSummaryConfigTests
{
    [Fact]
    public void SavedDefaultSummaryPromptUpgradesWithoutChangingCustomPrompts()
    {
        const string legacy = "你需要根据下面的运行日志，简单总结每条任务完成情况。\r\n请使用简洁中文输出，逐条列出任务结论。每条任务须分析任务内容, 说明是完美完成还是有未完成的项.";
        Assert.Equal(AiSummaryCommonConfig.DefaultSummaryPrompt, AiSummaryCommonConfig.ResolveSummaryPrompt(legacy));
        Assert.Equal("按自定义条件判断", AiSummaryCommonConfig.ResolveSummaryPrompt("按自定义条件判断"));
    }

    [Fact]
    public void LegacyCommonProxyIsCopiedToEachProvider()
    {
        var config = new AiSummaryConfig
        {
            LegacyProxy = new AiSummaryProxyConfig
            {
                Enabled = true,
                Url = "http://127.0.0.1:7890",
                Username = "proxy-user",
                Password = "proxy-password"
            }
        };

        Assert.True(config.MigrateLegacyCommonConfig());
        Assert.Null(config.LegacyProxy);
        AssertProxy(config.ZhipuAi.Proxy);
        AssertProxy(config.ChatGpt.Proxy);
        AssertProxy(config.DeepSeek.Proxy);
    }

    [Fact]
    public void LegacyCommonProxyDoesNotOverwriteProviderProxy()
    {
        var configuredProxy = new AiSummaryProxyConfig
        {
            Enabled = true,
            Url = "http://127.0.0.1:8080"
        };
        var config = new AiSummaryConfig
        {
            LegacyProxy = new AiSummaryProxyConfig
            {
                Enabled = true,
                Url = "http://127.0.0.1:7890"
            }
        };
        config.ChatGpt.Proxy = configuredProxy;

        Assert.True(config.MigrateLegacyCommonConfig());
        Assert.Same(configuredProxy, config.ChatGpt.Proxy);
        Assert.Equal("http://127.0.0.1:7890", config.ZhipuAi.Proxy.Url);
        Assert.Equal("http://127.0.0.1:7890", config.DeepSeek.Proxy.Url);
    }

    [Fact]
    public void ProviderProxySettingsAreIndependentByDefault()
    {
        var config = new AiSummaryConfig();
        config.ZhipuAi.Proxy.Enabled = true;

        Assert.True(config.ZhipuAi.Proxy.Enabled);
        Assert.False(config.ChatGpt.Proxy.Enabled);
        Assert.False(config.DeepSeek.Proxy.Enabled);
    }

    [Fact]
    public void LegacyProxyJsonIsMigratedToProviderConfig()
    {
        const string json = "{\"proxy\":{\"enabled\":true,\"url\":\"http://127.0.0.1:7890\"}}";
        var config = JsonSerializer.Deserialize<AiSummaryConfig>(
            json,
            new JsonSerializerOptions { PropertyNameCaseInsensitive = true });

        Assert.NotNull(config);
        Assert.True(config!.MigrateLegacyCommonConfig());
        Assert.True(config.ChatGpt.Proxy.Enabled);
        Assert.Equal("http://127.0.0.1:7890", config.ChatGpt.Proxy.Url);
        Assert.Null(config.LegacyProxy);
    }

    private static void AssertProxy(AiSummaryProxyConfig proxy)
    {
        Assert.True(proxy.Enabled);
        Assert.Equal("http://127.0.0.1:7890", proxy.Url);
        Assert.Equal("proxy-user", proxy.Username);
        Assert.Equal("proxy-password", proxy.Password);
    }
}

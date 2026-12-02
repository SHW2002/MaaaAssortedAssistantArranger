using System.Text.Json;
using System.Text.RegularExpressions;

namespace Game_Daily_Routine_Launcher;

internal sealed partial class AiTaskOutcomes
{
    public Dictionary<string, (string Name, bool Succeeded)> Items { get; } = new(StringComparer.OrdinalIgnoreCase);
    public bool AllCompleted { get; private set; }

    public static AiTaskOutcomes Read(IReadOnlyList<string> logs)
    {
        var outcomes = new AiTaskOutcomes();
        foreach (var entry in logs)
            foreach (var line in entry.Split('\n'))
                outcomes.Observe(LogTimestamp().Replace(line.Trim(), ""));
        return outcomes;
    }

    private void Observe(string line)
    {
        if (line.StartsWith('{'))
        {
            var webhook = ReadSavedMarkdown(line);
            if (webhook is not null)
                foreach (var value in webhook.Split('\n'))
                    ObservePlainText(value.Trim());
            return;
        }
        ObservePlainText(line);
    }

    private void ObservePlainText(string line)
    {
        var oneDragon = OneDragonResult().Match(line);
        if (oneDragon.Success)
        {
            Set(oneDragon.Groups[1].Value, oneDragon.Groups[2].Value == "成功");
            return;
        }

        if (line.StartsWith("三月七小助手", StringComparison.Ordinal))
        {
            var delimiter = line.IndexOf(')');
            if (delimiter >= 0)
                line = line[(delimiter + 1)..].Trim();
        }

        switch (line.TrimEnd('。', '！', '!'))
        {
            case "邮件奖励已领取": Set("领取邮件奖励", true); return;
            case "每日实训已完成": Set("每日实训", true); return;
            case "检查到每日奖励未领取，请手动查看": Set("领取每日奖励", false); return;
            case "每日任务已完成":
            case "成功执行任务, 正在退出游戏和App":
                AllCompleted = true;
                Set("每日任务", true);
                return;
            case "任务已全部完成":
                AllCompleted = true;
                return;
        }

        var colon = line.AsSpan().IndexOfAny(':', '：');
        if (colon < 0)
            return;
        var label = line[..colon].TrimEnd();
        var names = line[(colon + 1)..].Trim();
        switch (label)
        {
            case "任务完成":
            case "任务失败":
                Set(names, label == "任务完成");
                break;
            case "✅ 成功指令":
            case "❌ 失败指令":
            case "❌️ 失败指令":
                foreach (var item in names.Split([',', '，', '、'], StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
                    Set(item, label == "✅ 成功指令");
                break;
        }
    }

    private static string? ReadSavedMarkdown(string line)
    {
        try
        {
            using var document = JsonDocument.Parse(line);
            return document.RootElement.ValueKind == JsonValueKind.Object &&
                document.RootElement.TryGetProperty("markdown", out var markdown) &&
                markdown.ValueKind == JsonValueKind.Object && markdown.TryGetProperty("content", out var content) &&
                content.ValueKind == JsonValueKind.String ? content.GetString() : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private void Set(string name, bool succeeded)
    {
        if (IsSubtask(name))
            Items[AiDetailedTaskSummary.NormalizeItemName(name)] = (name, succeeded);
    }

    internal static bool IsSubtask(string name)
    {
        var key = AiDetailedTaskSummary.NormalizeItemName(name);
        return key.Length > 0 && key is not ("结束进程" or "启动游戏" or "退出游戏" or "开始唤醒") &&
            !ProcessLifecycle().IsMatch(key);
    }

    [GeneratedRegex(@"^\[\d{2}:\d{2}:\d{2}\]\s*")]
    private static partial Regex LogTimestamp();

    [GeneratedRegex(@"^任务「([^」]+)」\s*运行(成功|失败)[。！!]?$")]
    private static partial Regex OneDragonResult();

    [GeneratedRegex(@"进程(?:已)?(?:启动|退出|关闭|结束)$")]
    private static partial Regex ProcessLifecycle();
}

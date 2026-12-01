using System.Text;
using System.Text.Json;

namespace Game_Daily_Routine_Launcher;

internal static class AiDetailedTaskSummary
{
    private static readonly Dictionary<string, string> StatusLabels = new(StringComparer.Ordinal)
    {
        ["完美完成"] = "✅ 完美完成",
        ["有未完成的项"] = "⚠️ 有未完成的项",
        ["未完成"] = "❌️ 未完成",
        ["无计划"] = "🈚 无计划",
        ["无法判断"] = "❔ 无法判断"
    };

    public const string OutputInstructions = """
        只返回一个 JSON 对象，包含 status（字符串）、succeeded（字符串数组）、failed（字符串数组）。
        status 取完美完成、有未完成的项、未完成、无计划、无法判断之一。只有日志明确表明没有计划时才用无计划。
        客户端的已完成、助手的步骤结束或进程退出只表示流程结束。失败后重试，只有日志确认最终成功才记为成功；证据不足时用无法判断。
        优先采用助手汇总中的逐项成功和失败信息。succeeded 按出现顺序列出明确成功的子任务名，failed 列出最终失败或明确未完成的子任务名。数组里只写名字，每个子任务只按最终结果出现一次。跳过未计划执行的子任务，缺少证据的数组用 []。
        JSON 之外不要加任何文字，客户端会添加主任务名、耗时、状态 Emoji 和分行格式。
        """;

    public static string Grammar { get; } =
        """
        root ::= "{" ws "\"status\"" ws ":" ws "\"" status "\"" ws "," ws "\"succeeded\"" ws ":" ws items ws "," ws "\"failed\"" ws ":" ws items ws "}" ws
        items ::= "[" ws (item (ws "," ws item)*)? ws "]"
        item ::= "\"" ([^"\\{}\x00-\x1F] | "\\" (["\\/bfnrt] | "u" [0-9a-fA-F] [0-9a-fA-F] [0-9a-fA-F] [0-9a-fA-F]))+ "\""
        ws ::= [ \t\n\r]{0,4}
        """ + "\nstatus ::= " + string.Join(" | ", StatusLabels.Keys.Select(label => $"\"{label}\""));

    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNameCaseInsensitive = true };

    public static string ParseAndFormat(string response, IReadOnlyList<string>? logs = null)
    {
        var json = response.Trim();
        if (json.StartsWith("```", StringComparison.Ordinal) && json.EndsWith("```", StringComparison.Ordinal))
        {
            var firstLine = json.IndexOf('\n');
            if (firstLine >= 0 && firstLine < json.Length - 3)
                json = json[(firstLine + 1)..^3].Trim();
        }

        DetailedResponse? result;
        try
        {
            result = JsonSerializer.Deserialize<DetailedResponse>(json, JsonOptions);
        }
        catch (JsonException)
        {
            throw InvalidResponse();
        }

        if (result?.Status is null || result.Succeeded is null || result.Failed is null ||
            !StatusLabels.TryGetValue(result.Status.Trim(), out var label))
            throw InvalidResponse();

        var modelFailed = CleanItems(result.Failed);
        var modelSucceeded = CleanItems(result.Succeeded);
        var evidence = ReadExplicitOutcomes(logs ?? []);
        var failed = evidence.Values.Where(item => !item.Succeeded).Select(item => item.Name)
            .Concat(modelFailed.Where(item => !evidence.ContainsKey(NormalizeItemName(item)))).ToArray();
        var failedNames = failed.Select(NormalizeItemName).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var succeeded = evidence.Values.Where(item => item.Succeeded).Select(item => item.Name)
            .Concat(modelSucceeded.Where(item =>
                !evidence.ContainsKey(NormalizeItemName(item)) && !failedNames.Contains(NormalizeItemName(item)))).ToArray();

        var status = result.Status.Trim();
        if (evidence.Values.Any(item => !item.Succeeded) && (succeeded.Length > 0 || status is "完美完成" or "无计划"))
        {
            label = StatusLabels["有未完成的项"];
        }
        else if ((status == "完美完成" && failed.Length > 0) ||
                 (status == "无计划" && (succeeded.Length > 0 || failed.Length > 0)))
        {
            throw InvalidResponse();
        }

        var report = new StringBuilder();
        report.AppendLine($"  完成情况: {label}");
        report.AppendLine("  详细信息:");
        var details = succeeded.Select(item => $"✅ {item}").Concat(failed.Select(item => $"❌️ {item}"));
        var rows = details.Chunk(2).ToArray();
        var leftWidth = rows.Where(row => row.Length == 2)
            .Select(row => ReportTextWidth.Measure(row[0])).DefaultIfEmpty().Max();
        foreach (var row in rows)
        {
            report.Append("  ").Append(row[0]);
            if (row.Length == 2)
            {
                var padding = leftWidth - ReportTextWidth.Measure(row[0]);
                report.Append('\u3000', padding / 2).Append(' ', padding % 2).Append(" | ").Append(row[1]);
            }
            report.AppendLine();
        }
        if (rows.Length == 0)
            report.AppendLine("  日志未提供可确认的子任务结果。");
        return report.ToString().TrimEnd();
    }

    private static string[] CleanItems(string?[] items) =>
        items.Where(item => !string.IsNullOrWhiteSpace(item) && !item.Contains('{') && !item.Contains('}'))
            .Select(item => string.Join(' ', item!.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)))
            .DistinctBy(NormalizeItemName, StringComparer.OrdinalIgnoreCase)
            .ToArray();

    private static string NormalizeItemName(string item)
    {
        var name = new StringBuilder(item.Length);
        foreach (var rune in item.EnumerateRunes())
        {
            if (Rune.IsLetterOrDigit(rune))
                name.Append(rune.ToString());
        }
        return name.Length == 0 ? item : name.ToString();
    }

    private static Dictionary<string, (string Name, bool Succeeded)> ReadExplicitOutcomes(IReadOnlyList<string> logs)
    {
        var outcomes = new Dictionary<string, (string Name, bool Succeeded)>(StringComparer.OrdinalIgnoreCase);
        foreach (var entry in logs)
        {
            foreach (var value in entry.Split('\n'))
            {
                var line = value.Trim();
                var colon = line.AsSpan().IndexOfAny(':', '：');
                if (colon < 0)
                    continue;

                var label = line[..colon].TrimEnd();
                var names = line[(colon + 1)..].Trim();
                string[] items = label switch
                {
                    "✅ 成功指令" or "❌ 失败指令" or "❌️ 失败指令" =>
                        names.Split([',', '，', '、'], StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries),
                    "任务完成" or "任务失败" => [names],
                    _ => []
                };
                var succeeded = label is "✅ 成功指令" or "任务完成";
                foreach (var name in items)
                {
                    if (name.Length == 0)
                        continue;
                    var normalized = NormalizeItemName(name);
                    if (normalized is "结束进程" or "启动游戏")
                        continue;
                    outcomes[normalized] = (name, succeeded);
                }
            }
        }

        return outcomes;
    }

    private static AiSummaryResponseException InvalidResponse() =>
        new("接口未返回有效的完成状态和子任务明细。", retryable: true);

    private sealed record DetailedResponse(string? Status, string?[]? Succeeded, string?[]? Failed);
}

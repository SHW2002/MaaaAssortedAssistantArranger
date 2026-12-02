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
        优先采用助手汇总、Webhook 正文和本地日志中的逐项结果。例如「邮件奖励已领取」应将「领取邮件奖励」放入 succeeded；「任务『咖啡店』运行失败」应将「咖啡店」放入 failed。
        即使整体状态无法判断，也要将日志中已确认的子任务名放入对应数组。数组里只写名字，每个子任务只按最终结果出现一次。跳过未计划执行的子任务，缺少证据的一侧才用 []。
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

        return Format(result, label, AiTaskOutcomes.Read(logs ?? []));
    }

    public static string? FormatFromLogs(IReadOnlyList<string> logs)
    {
        var evidence = AiTaskOutcomes.Read(logs);
        if (evidence.Items.Count == 0)
            return null;
        const string unknown = "无法判断";
        return Format(new(unknown, [], []), StatusLabels[unknown], evidence);
    }

    private static string Format(DetailedResponse result, string label, AiTaskOutcomes evidence)
    {
        var modelFailed = CleanItems(result.Failed!);
        var modelSucceeded = CleanItems(result.Succeeded!);
        var failed = evidence.Items.Values.Where(item => !item.Succeeded).Select(item => item.Name)
            .Concat(modelFailed.Where(item => !evidence.Items.ContainsKey(NormalizeItemName(item)))).ToArray();
        var failedNames = failed.Select(NormalizeItemName).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var succeeded = evidence.Items.Values.Where(item => item.Succeeded).Select(item => item.Name)
            .Concat(modelSucceeded.Where(item =>
                !evidence.Items.ContainsKey(NormalizeItemName(item)) && !failedNames.Contains(NormalizeItemName(item)))).ToArray();

        var status = result.Status!.Trim();
        if (evidence.Items.Values.Any(item => !item.Succeeded) && (succeeded.Length > 0 || status is "完美完成" or "无计划" or "无法判断"))
        {
            label = StatusLabels["有未完成的项"];
        }
        else if (evidence.AllCompleted && failed.Length == 0)
        {
            label = StatusLabels["完美完成"];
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
            .Where(AiTaskOutcomes.IsSubtask)
            .DistinctBy(NormalizeItemName, StringComparer.OrdinalIgnoreCase)
            .ToArray();

    internal static string NormalizeItemName(string item)
    {
        var name = new StringBuilder(item.Length);
        foreach (var rune in item.EnumerateRunes())
        {
            if (Rune.IsLetterOrDigit(rune))
                name.Append(rune.ToString());
        }
        return name.Length == 0 ? item : name.ToString();
    }

    private static AiSummaryResponseException InvalidResponse() =>
        new("接口未返回有效的完成状态和子任务明细。", retryable: true);

    private sealed record DetailedResponse(string? Status, string?[]? Succeeded, string?[]? Failed);
}

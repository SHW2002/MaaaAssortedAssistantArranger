using System.Text;
using System.Text.Json;

namespace Game_Daily_Routine_Launcher;

internal static class WeComTextMessageSplitter
{
    private const int MaximumContentBytes = 2048;
    private const string Placeholder = "__CONTENT__";

    public static IEnumerable<string> Split(string url, string template, string time, string message)
    {
        var budget = GetMessageByteBudget(url, template, time);
        if (budget < 4 || Encoding.UTF8.GetByteCount(message) <= budget)
        {
            yield return message;
            yield break;
        }

        for (var start = 0; start < message.Length;)
        {
            var end = start;
            var lastLineEnd = start;
            var byteCount = 0;
            while (end < message.Length)
            {
                Rune.DecodeFromUtf16(message.AsSpan(end), out var rune, out var consumed);
                byteCount += rune.Utf8SequenceLength;
                if (byteCount > budget)
                    break;

                end += consumed;
                if (rune.Value == '\n')
                    lastLineEnd = end;
            }

            var cut = end < message.Length && lastLineEnd > start ? lastLineEnd : end;
            yield return message[start..cut];
            start = cut;
        }
    }

    private static int GetMessageByteBudget(string url, string template, string time)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) ||
            !string.Equals(uri.Host, "qyapi.weixin.qq.com", StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(uri.AbsolutePath, "/cgi-bin/webhook/send", StringComparison.Ordinal))
            return 0;

        try
        {
            using var document = JsonDocument.Parse(template);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object ||
                !root.TryGetProperty("msgtype", out var msgType) ||
                msgType.ValueKind != JsonValueKind.String || msgType.GetString() != "text" ||
                !root.TryGetProperty("text", out var text) ||
                text.ValueKind != JsonValueKind.Object ||
                !text.TryGetProperty("content", out var content) ||
                content.ValueKind != JsonValueKind.String)
                return 0;

            var value = content.GetString()!;
            var withoutPlaceholders = value.Replace(Placeholder, string.Empty, StringComparison.Ordinal);
            var occurrences = (value.Length - withoutPlaceholders.Length) / Placeholder.Length;
            if (occurrences == 0)
                return 0;

            var overhead = Encoding.UTF8.GetByteCount(withoutPlaceholders.Replace("__TIME__", time, StringComparison.Ordinal));
            return (MaximumContentBytes - overhead) / occurrences;
        }
        catch (JsonException)
        {
            return 0;
        }
    }
}

using System.Text;

namespace Game_Daily_Routine_Launcher.Tests;

public class WeComTextMessageSplitterTests
{
    [Fact]
    public void SplitsLongSummaryWithinTextLimitWithoutLosingEmojiOrLines()
    {
        const string url = "https://qyapi.weixin.qq.com/cgi-bin/webhook/send?key=example";
        const string template = """{"msgtype":"text","text":{"content":"__TIME__\n__CONTENT__"}}""";
        const string time = "12:34:56";
        var line = string.Concat(Enumerable.Repeat("✅ 每日签到", 33)) + "\r\n";
        var summary = string.Concat(Enumerable.Repeat(line, 9)) + string.Concat(Enumerable.Repeat("⚠️", 800));

        var parts = WeComTextMessageSplitter.Split(url, template, time, summary).ToArray();

        Assert.True(parts.Length > 2);
        Assert.Equal(summary, string.Concat(parts));
        Assert.EndsWith("\r\n", parts[0]);
        Assert.All(parts, part =>
        {
            Assert.InRange(Encoding.UTF8.GetByteCount(time + "\n" + part), 1, 2048);
            Assert.Equal(part, new UTF8Encoding(false, true).GetString(new UTF8Encoding(false, true).GetBytes(part)));
        });
        Assert.Equal([summary], WeComTextMessageSplitter.Split("https://example.test/webhook", template, time, summary));
    }
}

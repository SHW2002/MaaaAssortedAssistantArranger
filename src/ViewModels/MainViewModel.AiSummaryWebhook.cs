namespace Game_Daily_Routine_Launcher;

public partial class MainViewModel
{
    private async Task LogFinalAiSummaryAsync(string message, string? rawBody = null)
    {
        AddLog(message, rawBody, pushWebhook: false);
        await PushFinalAiSummaryWebhookAsync(message, rawBody);
    }

    private async Task PushFinalAiSummaryWebhookAsync(string message, string? rawBody)
    {
        if (!WebhookEnabled || string.IsNullOrWhiteSpace(WebhookUrl))
            return;

        var time = DateTime.Now.ToString("HH:mm:ss");
        var parts = rawBody is null ? WeComTextMessageSplitter.Split(WebhookUrl, WebhookBody, time, message) : [message];
        foreach (var part in parts)
            await PushWebhookAsync(part, rawBody, time);
    }
}

using System.IO;
using System.Net;
using System.Net.Http;

namespace Game_Daily_Routine_Launcher;

internal static class AiSummaryRetryPolicy
{
    public const int RetryCount = 10;
    public const int DelaySeconds = 15;

    public static async Task<string> ExecuteAsync(
        Func<CancellationToken, Task<string>> requestAsync,
        int timeoutSeconds,
        Action<int, Exception> onRetry,
        Func<TimeSpan, Task> delayAsync,
        CancellationToken cancellationToken = default)
    {
        for (var retry = 0; ; retry++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                timeout.CancelAfter(TimeSpan.FromSeconds(Math.Max(timeoutSeconds, 1)));
                return await requestAsync(timeout.Token);
            }
            catch (Exception ex) when (!cancellationToken.IsCancellationRequested && retry < RetryCount && ShouldRetry(ex))
            {
                onRetry(retry + 1, ex);
                await delayAsync(TimeSpan.FromSeconds(DelaySeconds));
            }
        }
    }

    public static bool ShouldRetry(Exception exception)
    {
        return exception switch
        {
            AiSummaryResponseException responseException => responseException.Retryable,
            HttpRequestException httpException => IsTransient(httpException.StatusCode),
            OperationCanceledException => true,
            IOException => true,
            _ => false
        };
    }

    private static bool IsTransient(HttpStatusCode? statusCode)
    {
        if (!statusCode.HasValue)
            return true;

        var numericStatus = (int)statusCode.Value;
        return statusCode is HttpStatusCode.RequestTimeout or HttpStatusCode.Conflict ||
               numericStatus == 429 ||
               numericStatus >= 500;
    }
}

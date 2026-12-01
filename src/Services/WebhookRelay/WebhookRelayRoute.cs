using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.WebUtilities;
using System.Text;

namespace Game_Daily_Routine_Launcher;

public sealed record WebhookRelayRoute(string ForwardBaseUrl, string LocalPath)
{
    private const string TaskPrefix = "/maaa-task";

    public static bool TryCreate(string sourceUrl, out WebhookRelayRoute route, out string error)
    {
        if (TryParseSourceUrl(sourceUrl, out var uri))
        {
            route = new WebhookRelayRoute($"{uri.Scheme}://{uri.Authority}", PathString.FromUriComponent(uri.AbsolutePath).Value!);
            error = string.Empty;
            return true;
        }

        route = new WebhookRelayRoute(string.Empty, string.Empty);
        error = string.IsNullOrWhiteSpace(sourceUrl)
            ? "未配置原请求 URL。"
            : "原请求 URL 必须是有效的 HTTP 或 HTTPS 地址。";
        return false;
    }

    internal static string? BuildTaskRelayUrl(int port, string sourceUrl, string taskId)
    {
        if (port is < 1 or > 65_535 || string.IsNullOrWhiteSpace(taskId) || !TryParseSourceUrl(sourceUrl, out var uri))
            return null;

        var taskSegment = WebEncoders.Base64UrlEncode(Encoding.UTF8.GetBytes(taskId));
        return $"http://127.0.0.1:{port}{TaskPrefix}/{taskSegment}{uri.PathAndQuery}";
    }

    internal bool TryMap(HttpRequest request, out string forwardUrl, out string? taskId)
    {
        forwardUrl = string.Empty;
        taskId = null;
        var path = request.Path;
        if (!MatchesPath(path))
        {
            if (!path.StartsWithSegments(TaskPrefix, out var rest) || !rest.HasValue)
                return false;

            var value = rest.Value!;
            var separator = value.IndexOf('/', 1);
            if (separator <= 1)
                return false;

            path = new PathString(value[separator..]);
            if (!MatchesPath(path))
                return false;

            try
            {
                taskId = Encoding.UTF8.GetString(WebEncoders.Base64UrlDecode(value[1..separator]));
            }
            catch (FormatException)
            {
                return false;
            }
        }

        forwardUrl = $"{ForwardBaseUrl}{path}{request.QueryString}";
        return true;
    }

    private bool MatchesPath(PathString path) => path.Equals(LocalPath, StringComparison.OrdinalIgnoreCase);

    private static bool TryParseSourceUrl(string sourceUrl, out Uri uri)
    {
        return Uri.TryCreate(sourceUrl, UriKind.Absolute, out uri!) &&
               (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps);
    }
}

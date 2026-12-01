using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace Game_Daily_Routine_Launcher;

internal static class AiSummaryHttpRequest
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    public static string Serialize(object payload) => JsonSerializer.Serialize(payload, JsonOptions);

    public static async Task<string> SendAsync(
        HttpClient client, string apiUrl, string? apiKey, object payload, bool stream, string providerDisplayName,
        CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, apiUrl);
        if (!string.IsNullOrWhiteSpace(apiKey))
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
        request.Content = new StringContent(Serialize(payload), Encoding.UTF8, "application/json");

        using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            var body = await response.Content.ReadAsStringAsync(cancellationToken);
            var detail = ExtractErrorMessage(body);
            var status = $"{(int)response.StatusCode} {response.ReasonPhrase}".Trim();
            var message = string.IsNullOrWhiteSpace(detail)
                ? $"{providerDisplayName}请求失败（{status}）。"
                : $"{providerDisplayName}请求失败（{status}）：{detail}";
            throw new HttpRequestException(message, null, response.StatusCode);
        }

        return stream
            ? await OpenAiCompatibleResponseParser.ReadStreamedContentAsync(response, providerDisplayName, cancellationToken)
            : OpenAiCompatibleResponseParser.ExtractMessageFromJson(
                await response.Content.ReadAsStringAsync(cancellationToken), providerDisplayName,
                response.Content.Headers.ContentType?.MediaType, response.RequestMessage?.RequestUri);
    }

    private static string ExtractErrorMessage(string body)
    {
        if (string.IsNullOrWhiteSpace(body))
            return string.Empty;

        try
        {
            using var document = JsonDocument.Parse(body);
            if (document.RootElement.ValueKind == JsonValueKind.Object &&
                document.RootElement.TryGetProperty("error", out var error) &&
                error.ValueKind == JsonValueKind.Object &&
                error.TryGetProperty("message", out var message) &&
                message.ValueKind == JsonValueKind.String)
            {
                return message.GetString() ?? string.Empty;
            }
        }
        catch (JsonException)
        {
        }

        return body.Length <= 500 ? body.Trim() : $"{body[..500].Trim()}...";
    }
}

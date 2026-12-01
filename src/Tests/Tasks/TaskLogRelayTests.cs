using System.Collections.Concurrent;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

namespace Game_Daily_Routine_Launcher.Tests;

public class TaskLogRelayTests
{
    [Fact]
    public async Task RelayReportsTaggedAndSharedLogsAndPreservesOriginalRequest()
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.ConfigureKestrel(options => options.Listen(IPAddress.Loopback, 0));
        await using var upstream = builder.Build();
        var forwarded = new ConcurrentQueue<(string PathAndQuery, string Body)>();
        upstream.MapPost("/webhook", async (HttpRequest request) =>
        {
            using var reader = new StreamReader(request.Body);
            forwarded.Enqueue(($"{request.Path}{request.QueryString}", await reader.ReadToEndAsync()));
            return Results.Json(new { errcode = 0, errmsg = "ok" });
        });
        await upstream.StartAsync();

        using var relay = new WebhookRelayService();
        var logsReceived = new ConcurrentQueue<(string? TaskId, string Body)>();
        relay.TaskLogReceived += (taskId, body) => logsReceived.Enqueue((taskId, body));
        var port = GetAvailablePort();
        var sourceUrl = $"{upstream.Urls.Single()}/webhook?key=demo&extra=a%2Fb";
        var started = await relay.StartAsync(port, sourceUrl);
        Assert.True(started.Success, started.Message);

        using var client = new HttpClient { BaseAddress = new Uri($"http://127.0.0.1:{port}"), Timeout = TimeSpan.FromSeconds(5) };
        using var missing = await client.PostAsync("/other", new StringContent("ignored"));
        using var empty = await client.PostAsync("/webhook", new StringContent(" "));
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
        Assert.Equal(HttpStatusCode.OK, empty.StatusCode);
        Assert.Empty(logsReceived);

        const string taskId = "任务/1";
        const string payload = "{\"message\":\"running\"}";
        var taskUrl = WebhookRelayRoute.BuildTaskRelayUrl(port, sourceUrl, taskId);
        using var tagged = await client.PostAsync(taskUrl, new StringContent(payload));
        using var shared = await client.PostAsync("/webhook", new StringContent("shared"));
        Assert.Equal(HttpStatusCode.OK, tagged.StatusCode);
        Assert.Equal(HttpStatusCode.OK, shared.StatusCode);
        Assert.Equal("application/json", tagged.Content.Headers.ContentType?.MediaType);
        Assert.Equal("""{"errcode":0,"errmsg":"ok"}""", await tagged.Content.ReadAsStringAsync());
        Assert.Equal("OK", await shared.Content.ReadAsStringAsync());
        Assert.Equal([(taskId, payload), (null, "shared")], logsReceived.ToArray());
        Assert.Contains(("/webhook?key=demo&extra=a%2Fb", payload), forwarded);
    }

    private static int GetAvailablePort()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        return ((IPEndPoint)listener.LocalEndpoint).Port;
    }
}

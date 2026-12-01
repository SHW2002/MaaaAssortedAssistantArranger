using System.Collections.Concurrent;
using System.IO;
using System.Net;
using System.Net.Http;

namespace Game_Daily_Routine_Launcher.Tests;

public class AiTaskSummaryTests
{
    [Fact]
    public async Task EmptyAiResponseRetriesTenTimesAtFifteenSecondIntervals()
    {
        var calls = 0;
        var delays = new List<TimeSpan>();
        var retries = new List<int>();

        await Assert.ThrowsAsync<AiSummaryResponseException>(() => AiSummaryRetryPolicy.ExecuteAsync(_ =>
        {
            calls++;
            return Task.FromResult(OpenAiCompatibleResponseParser.ExtractMessageFromJson(
                """{"choices":[{"message":{"content":""}}]}""", "测试接口"));
        }, 1, (attempt, _) => retries.Add(attempt), delay =>
        {
            delays.Add(delay);
            return Task.CompletedTask;
        }));

        Assert.Equal(11, calls);
        Assert.Equal(Enumerable.Range(1, 10), retries);
        Assert.Equal(10, delays.Count);
        Assert.All(delays, delay => Assert.Equal(TimeSpan.FromSeconds(15), delay));
    }

    [Fact]
    public async Task PermanentRequestErrorIsReportedImmediately()
    {
        await Assert.ThrowsAsync<HttpRequestException>(() => AiSummaryRetryPolicy.ExecuteAsync(
            _ => throw new HttpRequestException("Unauthorized", null, HttpStatusCode.Unauthorized),
            1, (_, _) => Assert.Fail("An unauthorized request must not be retried."),
            _ => throw new InvalidOperationException("An unauthorized request must not wait.")));
    }

    [Fact]
    public void ClientAddsNameAndDurationEvenWhenAiHasNoResult()
    {
        var task = new AiTaskSummaryInput("task", "明日方舟", TimeSpan.FromSeconds(90), TaskState.TimedOut, []);
        Assert.Equal(["- 明日方舟", "  耗时: 00:01:30", "  完成情况: 部分完成"],
            task.FormatReportLine(AiTaskSummaryInput.ParseStatus("部分完成。")).Split(Environment.NewLine));
        Assert.Equal(["- 明日方舟", "  耗时: 00:01:30", "  完成情况: 未获得 AI 结果（客户端状态：已超时）"],
            task.FormatReportLine(null).Split(Environment.NewLine));
        Assert.Throws<AiSummaryResponseException>(() => AiTaskSummaryInput.ParseStatus("明日方舟部分完成，耗时 90 秒"));
    }

    [Fact]
    public void SavedTwoSectionLayoutRequestsStatusAndSubtasks()
    {
        const string saved = "必须以明确日志为依据。 回复格式：\n完成情况: ✅ 完美完成/🈚 无计划\n详细信息: 列出各任务。";
        var task = new AiTaskSummaryInput("task", "明日方舟", TimeSpan.Zero, TaskState.Completed, []);

        var prompt = task.BuildPrompt(saved);

        Assert.Equal(AiTaskSummaryFormat.Detailed, AiTaskSummaryInput.GetFormat(saved));
        Assert.Contains("必须以明确日志为依据。", prompt);
        Assert.Contains("status", prompt);
        Assert.Contains("succeeded", prompt);
        Assert.Contains("failed", prompt);
        Assert.DoesNotContain("只输出以下四个完成状态之一", prompt);
        Assert.Equal(AiTaskSummaryFormat.StatusOnly, AiTaskSummaryInput.GetFormat(AiSummaryCommonConfig.DefaultSummaryPrompt));
        Assert.Contains("自定义依据", task.BuildPrompt("回复格式：仍以自定义依据判断。"));
    }

    [Fact]
    public void DetailedReportHasTheRequestedEmojiAndTwoSubtasksPerLine()
    {
        var task = new AiTaskSummaryInput("zzz", "绝区零", TimeSpan.FromMinutes(10), TaskState.Completed, []);
        var modelOutput = """
            ```json
            {"status":"有未完成的项","succeeded":["领取邮件","每日签到","🚗丽都城募"],"failed":["丽都城募"]}
            ```
            """;

        var report = task.FormatReportLine(AiDetailedTaskSummary.ParseAndFormat(modelOutput), AiTaskSummaryFormat.Detailed);

        Assert.Equal([
            "- 绝区零",
            "  耗时: 00:10:00",
            "  完成情况: ⚠️ 有未完成的项",
            "  详细信息:",
            "  ✅ 领取邮件 | ✅ 每日签到",
            "  ❌️ 丽都城募"
        ], report.Split(Environment.NewLine));
        Assert.Throws<AiSummaryResponseException>(() => AiDetailedTaskSummary.ParseAndFormat(
            """{"status":"完美完成","succeeded":[],"failed":["丽都城募"]}"""));
        Assert.Contains("完成情况: ❔ 未获得 AI 结果", task.FormatReportLine(null, AiTaskSummaryFormat.Detailed));
    }

    [Fact]
    public void DetailedReportAlignsSeparatorsForChineseAndCombinedCharacters()
    {
        var summary = AiDetailedTaskSummary.ParseAndFormat("""
            {"status":"有未完成的项","succeeded":["清体力","委托奖励","👩‍💻 Check","每日实训"],
             "failed":["Cafe\u0301X","环境监测","最后一个单列子任务名称更长"]}
            """);

        Assert.Equal([
            "  ✅ 清体力\u3000 | ✅ 委托奖励",
            "  ✅ 👩‍💻 Check | ✅ 每日实训",
            "  ❌️ Cafe\u0301X\u3000  | ❌️ 环境监测",
            "  ❌️ 最后一个单列子任务名称更长"
        ], summary.Split(Environment.NewLine)[2..]);
    }

    [Fact]
    public void DetailedReportUsesExplicitSubtaskResultsWhenTheModelLeavesThemOut()
    {
        var summary = AiDetailedTaskSummary.ParseAndFormat(
            """{"status":"完美完成","succeeded":[],"failed":[]}""",
            ["❌ 失败指令：丽都城募\n✅ 成功指令：邮件, 每日签到", "任务完成: ⛔ 结束进程"]);

        Assert.Contains("完成情况: ⚠️ 有未完成的项", summary);
        Assert.Contains("✅ 邮件", summary);
        Assert.Contains("✅ 每日签到", summary);
        Assert.Contains("❌️ 丽都城募", summary);
        Assert.DoesNotContain("结束进程", summary);
    }

    [Fact]
    public void LocalModelSelectionUsesOnlyGgufFilesInTheInstallation()
    {
        var installation = Directory.CreateTempSubdirectory("maaa-model-test-");
        try
        {
            var modelPath = Path.Combine(installation.CreateSubdirectory("models").FullName, "example.gguf");
            File.WriteAllText(modelPath, string.Empty);

            Assert.Equal(modelPath, LocalAiModelCatalog.ResolveModelPath(installation.FullName, "example.gguf"));
            Assert.Throws<InvalidOperationException>(() => LocalAiModelCatalog.ResolveModelPath(installation.FullName, "..\\example.gguf"));
            Assert.Throws<InvalidOperationException>(() => LocalAiModelCatalog.ResolveModelPath(installation.FullName, "missing.gguf"));
        }
        finally
        {
            installation.Delete(recursive: true);
        }
    }

    [Fact]
    public async Task RecentPromptLogReplaysSeparateTasksWithTheirOriginalMetadata()
    {
        var logDirectory = Directory.CreateTempSubdirectory("maaa-prompt-test-");
        try
        {
            var service = new AiPromptLogService(logDirectory.FullName);
            await File.WriteAllTextAsync(Path.Combine(logDirectory.FullName, "aiprompt.log"), "旧版混合日志");
            Assert.False(service.HasAvailablePromptLog());

            var first = new AiTaskSummaryInput("first", "第一项", TimeSpan.FromSeconds(15), TaskState.Completed, ["first-only"]);
            var second = new AiTaskSummaryInput("second", "第二项", TimeSpan.FromSeconds(26), TaskState.Error, ["second-only"]);
            await service.WriteAsync([first, second], "原提示");

            Assert.True(service.HasAvailablePromptLog());
            var tasks = await service.ReadLatestTasksAsync();
            Assert.Equal(["first", "second"], tasks.Select(task => task.Id));
            Assert.Equal(first.Duration, tasks[0].Duration);
            Assert.Equal(second.State, tasks[1].State);
            Assert.Equal(first.Logs, tasks[0].Logs);
            Assert.Equal(second.Logs, tasks[1].Logs);
            Assert.Contains("新提示", tasks[0].BuildPrompt("新提示"));
        }
        finally
        {
            logDirectory.Delete(recursive: true);
        }
    }

    [Fact]
    public async Task ReportsRequestOneTaskAtATimeAndShareTheQueueWithConnectionTests()
    {
        var provider = new BlockingSummaryProvider();
        var service = new AiSummaryService(new Dictionary<AiSummaryProviderType, IAiSummaryProvider>
        {
            [provider.ProviderType] = provider
        });
        var config = new AiSummaryConfig { Provider = provider.ProviderType };
        AiTaskSummaryInput[] tasks =
        [
            new("first", "第一项", TimeSpan.Zero, TaskState.Completed, ["first-only"]),
            new("second", "第二项", TimeSpan.Zero, TaskState.Error, ["second-only"]),
            new("third", "第三项", TimeSpan.Zero, TaskState.Completed, ["third-only"])
        ];
        var failures = new List<string>();
        var reportTask = service.GenerateTaskReportAsync(config, tasks, 10,
            (_, _, _) => Assert.Fail("A permanent request error must not be retried."),
            (task, _) => failures.Add(task.Id));
        var connectionTest = service.GenerateWithRetryAsync(config, "connection test", 10,
            (_, _) => Assert.Fail("The connection test should succeed on its first attempt."));

        try
        {
            Assert.Equal(["first"], provider.Requests.ToArray());
        }
        finally
        {
            provider.ReleaseFirst.TrySetResult();
        }

        var (report, resultCount) = await reportTask.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal("连接正常", await connectionTest.WaitAsync(TimeSpan.FromSeconds(5)));
        Assert.Equal(["first", "second", "third"], provider.Requests.Where(request => request != "connection"));
        Assert.False(provider.RequestsOverlapped);
        Assert.Equal(["second"], failures);
        Assert.Equal(2, resultCount);
        Assert.Equal([
            "- 第一项",
            "  耗时: 00:00:00",
            "  完成情况: 全部完成",
            "- 第二项",
            "  耗时: 00:00:00",
            "  完成情况: 未获得 AI 结果（客户端状态：出错）",
            "- 第三项",
            "  耗时: 00:00:00",
            "  完成情况: 部分完成"
        ], report.Split(Environment.NewLine));
    }

    private sealed class BlockingSummaryProvider : IAiSummaryProvider
    {
        private int _inFlight;
        private int _requestsOverlapped;

        public AiSummaryProviderType ProviderType => AiSummaryProviderType.ZhipuAi;
        public ConcurrentQueue<string> Requests { get; } = new();
        public TaskCompletionSource ReleaseFirst { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public bool RequestsOverlapped => Volatile.Read(ref _requestsOverlapped) != 0;

        public async Task<string> GenerateAsync(AiSummaryConfig config, string prompt, CancellationToken cancellationToken)
        {
            if (Interlocked.Increment(ref _inFlight) > 1)
                Interlocked.Exchange(ref _requestsOverlapped, 1);

            try
            {
                if (prompt.Contains("first-only"))
                {
                    Requests.Enqueue("first");
                    await ReleaseFirst.Task.WaitAsync(cancellationToken);
                    return "全部完成";
                }

                if (prompt.Contains("second-only"))
                {
                    Requests.Enqueue("second");
                    throw new HttpRequestException("Unauthorized", null, HttpStatusCode.Unauthorized);
                }

                if (prompt.Contains("third-only"))
                {
                    Requests.Enqueue("third");
                    return "部分完成";
                }

                Requests.Enqueue("connection");
                return "连接正常";
            }
            finally
            {
                Interlocked.Decrement(ref _inFlight);
            }
        }

        public string BuildRequestBodyJson(AiSummaryConfig config, string prompt) => throw new NotSupportedException();
    }
}

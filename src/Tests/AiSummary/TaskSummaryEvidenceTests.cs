using System.IO;
using System.IO.Compression;

namespace Game_Daily_Routine_Launcher.Tests;

public class TaskSummaryEvidenceTests
{
    private static readonly DateTime Start = new(2026, 12, 2, 6, 45, 0);
    private static readonly DateTime End = Start.AddMinutes(20);

    [Fact]
    public void DetailsSurviveEmptyModelArraysAndKeepTheFinalOutcome()
    {
        const string response = """{"status":"无法判断","succeeded":["Wuthering Waves 进程已退出"],"failed":[]}""";
        var report = AiDetailedTaskSummary.ParseAndFormat(response,
        [
            "[05:05:12] Webhook 日志\n文本内容：\n三月七小助手|･ω･)\n邮件奖励已领取",
            "任务「咖啡店」运行失败",
            "任务「咖啡店」运行成功",
            "任务「咖啡店」节点「选择商品」\n运行「失败」",
            "[06:40:00] 任务失败：环境监测",
            """{"msgtype":"markdown","markdown":{"content":"每日任务已完成"}}"""
        ]);

        Assert.Contains("✅ 领取邮件奖励", report);
        Assert.Contains("✅ 咖啡店", report);
        Assert.DoesNotContain("❌️ 咖啡店", report);
        Assert.Contains("❌️ 环境监测", report);
        Assert.Contains("✅ 每日任务", report);
        Assert.Contains("⚠️ 有未完成的项", report);
        Assert.DoesNotContain("进程已退出", report);
        Assert.DoesNotContain("日志未提供", report);
    }

    [Fact]
    public void NativeMaaEndResultsCrossRotationAndSkipScheduledAndShutdownActions()
    {
        var install = Directory.CreateTempSubdirectory("maaa-evidence-");
        try
        {
            var debug = install.CreateSubdirectory("debug").FullName;
            using (var file = File.Create(Path.Combine(debug, "maafw.bak.2026.12.02-06.50.00.000.log.gz")))
            using (var zip = new GZipStream(file, CompressionMode.Compress))
            using (var writer = new StreamWriter(zip))
            {
                writer.WriteLine(Event("06:44:00", "Tasker.Task.Succeeded", """{"entry":"stale","task_id":1}"""));
                writer.WriteLine(Event("06:45:30", "Tasker.Task.Succeeded", """{"entry":"GameLauncherMain","task_id":2}"""));
                writer.WriteLine(Event("06:46:00", "Tasker.Task.Succeeded", """{"entry":"VisitFriendsMain","task_id":2}"""));
                writer.WriteLine(Event("06:49:00", "Tasker.Task.Starting", """{"entry":"AutoCollectSchedule","task_id":3}"""));
                writer.WriteLine(Event("06:49:01", "Node.Action.Starting", """{"focus":{"Node.Action.Starting":"根据执行周期跳过任务"},"task_id":32}"""));
            }
            File.WriteAllLines(Path.Combine(debug, "maafw.log"),
            [
                Event("06:50:01", "Tasker.Task.Succeeded", """{"entry":"AutoCollectSchedule","task_id":3}"""),
                Event("06:50:02", "Tasker.Task.Failed", """{"entry":"EnvironmentMonitoringMain","task_id":4}"""),
                Event("06:50:02", "Tasker.Task.Failed", """{"entry":"EnvironmentMonitoringMain","task_id":4}"""),
                Event("06:50:03", "Tasker.Task.Succeeded", """{"entry":"MXU_KILLPROC","task_id":5}""")
            ]);

            var task = new GameTaskConfig { Id = "maaend", ToolPath = Path.Combine(install.FullName, "MaaEnd.exe") };
            var result = TaskSummaryLogReader.Read(task, Start, End);
            Assert.Equal(["任务完成：拜访好友", "任务失败：环境监测"], result.Select(entry => entry.Message));
        }
        finally
        {
            install.Delete(recursive: true);
        }
    }

    private static string Event(string time, string name, string details) =>
        $"[2026-12-02 {time}.000][INF] !!!OnEventNotify!!! [msg={name}] [details={details}] ";
}

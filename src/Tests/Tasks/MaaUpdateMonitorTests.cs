using System.Diagnostics;
using System.IO;

namespace Game_Daily_Routine_Launcher.Tests;

public sealed class MaaUpdateMonitorTests : IDisposable
{
    private readonly DirectoryInfo _directory = Directory.CreateTempSubdirectory();
    private readonly CancellationTokenSource _timeout = new(TimeSpan.FromSeconds(12));
    private string FilePath(string name) => Path.Combine(_directory.FullName, name);

    public MaaUpdateMonitorTests()
    {
        foreach (var file in Directory.EnumerateFiles(AppContext.BaseDirectory, "MaaStub.*"))
            File.Copy(file, FilePath(Path.GetFileName(file)));
        foreach (var name in new[] { "MAA.exe", "MAA.Updater.exe" })
            File.Copy(FilePath("MaaStub.exe"), FilePath(name));
    }

    private GameTaskConfig Config(string role = "initial") => new()
    {
        Id = "maa", ToolPath = FilePath("MAA.exe"), ToolArgs = role, RelatedProcessNames = "Unused" + Guid.NewGuid()
    };

    [Fact]
    public async Task ChainWaitsForRelaunchAndCapturesPostUpdateResults()
    {
        using var runner = new TaskChainRunner(new AudioService());
        var task = Config();
        var next = Config("next");
        next.Id = "next";
        var run = runner.RunChainAsync([task, next], false);
        Signal("start-update");
        using var updater = await StartedAsync("updater");
        Assert.False(run.IsCompleted);
        Signal("finish-update");
        using var replacement = await StartedAsync("replacement");
        await updater.WaitForExitAsync(_timeout.Token);
        Assert.False(File.Exists(FilePath("next.pid")));
        Assert.False(run.IsCompleted);
        Signal("finish-task");
        Assert.True(await run.WaitAsync(_timeout.Token));
        Assert.True(replacement.HasExited);
        Assert.True(File.Exists(FilePath("next.pid")));
        var input = AiTaskSummaryInput.FromRun(runner.TaskRuns[0]);
        Assert.Contains(input.Logs, line => line.EndsWith("任务完成：理智作战", StringComparison.Ordinal));
    }

    [Fact]
    public async Task StoppingDuringUpdateCleansUpTheReplacement()
    {
        using var session = new TaskProcessService(100).Launch(Config());
        using var stop = new CancellationTokenSource();
        var wait = session.WaitForExitAsync(stop.Token);
        Signal("start-update");
        using var updater = await StartedAsync("updater");
        stop.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => wait);
        var cleanup = session.TerminateAsync();
        Signal("finish-update");
        await cleanup.WaitAsync(_timeout.Token);
        Assert.True(updater.HasExited);
        var pid = int.Parse(File.ReadAllText(FilePath("relaunched.pid")));
        Assert.Throws<ArgumentException>(() => Process.GetProcessById(pid));
    }

    [Fact]
    public async Task FastUpdaterIsFollowedEvenIfAlreadyExitedAndStopTargetsOnlyThisRun()
    {
        using var other = Process.Start(new ProcessStartInfo(FilePath("MAA.exe"), "other") { UseShellExecute = false })!;
        using var session = new TaskProcessService(100).Launch(Config());
        Signal("start-update");
        using var updater = await StartedAsync("updater");
        Signal("finish-update");
        using var replacement = await StartedAsync("replacement");
        await updater.WaitForExitAsync(_timeout.Token);
        using var stop = new CancellationTokenSource();
        var wait = session.WaitForExitAsync(stop.Token);
        Assert.False(wait.IsCompleted);
        stop.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => wait);
        await session.TerminateAsync().WaitAsync(_timeout.Token);
        Assert.True(replacement.HasExited);
        Assert.False(other.HasExited);
        Signal("finish-other");
        await other.WaitForExitAsync(_timeout.Token);
    }

    [Fact]
    public async Task MissingRelaunchIsReportedAsFailure()
    {
        using var session = new TaskProcessService(100).Launch(Config());
        var wait = session.WaitForExitAsync(_timeout.Token);
        Signal("fail-update");
        Signal("start-update");
        using var updater = await StartedAsync("updater");
        Signal("finish-update");
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => wait);
        Assert.Contains("未检测到重新启动", error.Message);
    }

    [Fact]
    public async Task OrdinaryExitIgnoresOtherInstancesAtTheSamePath()
    {
        using var other = Process.Start(new ProcessStartInfo(FilePath("MAA.exe"), "other") { UseShellExecute = false })!;
        using var session = new TaskProcessService(100).Launch(Config("normal"));
        await session.WaitForExitAsync(_timeout.Token);
        await session.TerminateAsync().WaitAsync(_timeout.Token);
        Assert.False(other.HasExited);
        Signal("finish-other");
        await other.WaitForExitAsync(_timeout.Token);
    }

    private void Signal(string name) => File.WriteAllText(FilePath(name), "");

    private async Task<Process> StartedAsync(string role)
    {
        var file = FilePath(role + ".pid");
        while (true)
        {
            await Task.Delay(20, _timeout.Token);
            if (File.Exists(file) && int.TryParse(await File.ReadAllTextAsync(file), out var pid))
                return Process.GetProcessById(pid);
        }
    }

    public void Dispose()
    {
        _timeout.Dispose();
        foreach (var file in _directory.GetFiles("*.pid"))
        {
            if (!int.TryParse(File.ReadAllText(file.FullName), out var pid)) continue;
            try
            {
                using var process = Process.GetProcessById(pid);
                if (Path.GetDirectoryName(process.MainModule?.FileName) != _directory.FullName) continue;
                process.Kill();
                process.WaitForExit(5000);
            }
            catch (Exception ex) when (ex is ArgumentException or InvalidOperationException) { }
        }
        _directory.Delete(true);
    }
}

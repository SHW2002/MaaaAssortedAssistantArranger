using System.Diagnostics;

// The test copies this apphost as both MAA.exe and MAA.Updater.exe in a private directory.
Directory.SetCurrentDirectory(AppContext.BaseDirectory);
using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(25));
try
{
    var role = args.Single();
    File.WriteAllText(role + ".pid", Environment.ProcessId.ToString());
    if (role == "initial")
    {
        await WaitFor("start-update");
        Start("MAA.Updater.exe", "updater");
    }
    else if (role == "updater")
    {
        await WaitFor("finish-update");
        if (!File.Exists("fail-update"))
            File.WriteAllText("relaunched.pid", Start("MAA.exe", "replacement").ToString());
    }
    else if (role == "replacement")
    {
        await WaitFor("finish-task");
        Directory.CreateDirectory("debug");
        File.WriteAllText(@"debug\gui.log",
            $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff}][INF][TaskQueueViewModel] <2> 完成任务: 理智作战");
    }
    else if (role == "other") await WaitFor("finish-other");
    return 0;
}
catch (OperationCanceledException) { return 1; }

async Task WaitFor(string signal)
{
    while (!File.Exists(signal)) await Task.Delay(20, timeout.Token);
}

static int Start(string file, string role)
{
    using var process = Process.Start(new ProcessStartInfo(Path.GetFullPath(file), role) { UseShellExecute = false })!;
    return process.Id;
}

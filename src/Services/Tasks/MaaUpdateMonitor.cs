using System.ComponentModel;
using System.Diagnostics;
using System.IO;

namespace Game_Daily_Routine_Launcher;

// MAA starts MAA.Updater before exiting. The updater starts the new MAA before
// exiting in turn. The job survives both handoffs, even if we miss the updater.
internal sealed class MaaUpdateMonitor : IDisposable
{
    private readonly OwnedProcessJob? _job;
    private readonly string _maaPath;
    private readonly string _updaterPath;
    private readonly Process _original;
    private Process _current;
    private bool _updating;
    private bool _finished;

    public MaaUpdateMonitor(Process original, string maaPath)
    {
        _original = _current = original;
        _maaPath = maaPath;
        _updaterPath = Path.Combine(Path.GetDirectoryName(maaPath)!, "MAA.Updater.exe");
        try
        {
            _job = OwnedProcessJob.Create(killOnClose: false);
            _job.Assign(original);
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException)
        {
            _job?.Dispose();
            _job = null;
            RuntimeLogService.WriteMessage($"无法跟踪 MAA 更新子进程，仅监控原进程：{ex.Message}");
        }
    }

    public async Task WaitForExitAsync(CancellationToken token)
    {
        while (true)
        {
            await _current.WaitForExitAsync(token).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            if (FollowSuccessor()) continue;
            if (!_updating)
            {
                _finished = true;
                return;
            }

            // The new process may still be initializing its main module.
            for (var i = 0; i < 10 && _updating; i++)
            {
                await Task.Delay(100, token).ConfigureAwait(false);
                FollowSuccessor();
            }
            if (_updating)
                throw new InvalidOperationException("MAA 更新器已退出，但未检测到重新启动的 MAA。");
        }
    }

    // The runner cancels and joins the monitor before cleanup. A cancellation
    // can coincide with either handoff. Give an active updater time to finish.
    public async Task<Process> GetCleanupTargetAsync()
    {
        if (_finished) return _current;
        if (_current.HasExited) FollowSuccessor();
        if (_updating && !_current.HasExited)
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            try { await _current.WaitForExitAsync(timeout.Token); }
            catch (OperationCanceledException) when (timeout.IsCancellationRequested) { return _current; }
            FollowSuccessor();
        }
        return _current;
    }

    private bool FollowSuccessor()
    {
        if (_job is null) return false;
        var updater = _updating ? null : FindOwnedProcess(_updaterPath);
        var next = updater ?? FindOwnedProcess(_maaPath);
        if (next is null) return false;
        if (_current != _original) _current.Dispose();
        _current = next;
        _updating = updater is not null;
        var name = _updating ? "MAA.Updater" : "MAA";
        RuntimeLogService.WriteMessage($"MAA 更新交接，继续等待 {name} (PID {next.Id}) 退出。");
        return true;
    }

    private Process? FindOwnedProcess(string path)
    {
        var candidates = Process.GetProcessesByName(Path.GetFileNameWithoutExtension(path));
        Process? match = null;
        try
        {
            foreach (var candidate in candidates)
            {
                try
                {
                    if (candidate.Id != _current.Id && _job!.Contains(candidate) && !candidate.HasExited
                        && string.Equals(candidate.MainModule?.FileName, path, StringComparison.OrdinalIgnoreCase))
                        return match = candidate;
                }
                catch (Exception ex) when (ex is Win32Exception or InvalidOperationException)
                {
                    // An unrelated process may be inaccessible, or the updater may already have exited.
                }
            }
            return null;
        }
        finally
        {
            foreach (var candidate in candidates)
                if (candidate != match) candidate.Dispose();
        }
    }

    public void Dispose()
    {
        if (_current != _original) _current.Dispose();
        _job?.Dispose();
    }
}

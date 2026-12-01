namespace Game_Daily_Routine_Launcher;

internal sealed record TaskRunResult(string Id, string Name, TimeSpan Duration, TaskState State, IReadOnlyList<LogEntryRecord> Logs);

public partial class TaskChainRunner
{
    private readonly object _taskLogGate = new();
    private readonly List<TaskRunCapture> _taskRunCaptures = [];
    private TaskRunCapture? _currentTaskRun;
    private TaskLogWatchdog? _logWatchdog;

    internal IReadOnlyList<TaskRunResult> TaskRuns { get; private set; } = [];

    private void BeginTaskRun(GameTaskConfig task)
    {
        lock (_taskLogGate)
        {
            _currentTaskRun = new TaskRunCapture(task.Id, task.Name, Clock.GetTimestamp());
            _taskRunCaptures.Add(_currentTaskRun);
        }
    }

    private void CompleteTaskRun(TaskState state)
    {
        lock (_taskLogGate)
        {
            var run = _currentTaskRun!;
            run.Duration = Clock.GetElapsedTime(run.StartedAt);
            run.State = state;
            _currentTaskRun = null;
        }
    }

    private void FinishTaskRuns()
    {
        lock (_taskLogGate)
        {
            TaskRuns = _taskRunCaptures
                .Where(run => run.State.HasValue)
                .Select(run => new TaskRunResult(run.Id, run.Name, run.Duration, run.State!.Value, run.Logs.ToArray()))
                .ToArray();
            _taskRunCaptures.Clear();
            _currentTaskRun = null;
        }
    }

    private void Log(string message)
    {
        lock (_taskLogGate)
            _currentTaskRun?.Logs.Add(new(Clock.GetLocalNow().DateTime, message));

        LogMessage?.Invoke(message);
    }

    internal void ReportTaskLog(string? taskId, string rawBody)
    {
        if (taskId is null)
            return;

        lock (_taskLogGate)
        {
            var source = _taskRunCaptures.FindLast(run => string.Equals(run.Id, taskId, StringComparison.OrdinalIgnoreCase));
            if (source is null)
                return;

            source.Logs.Add(new(Clock.GetLocalNow().DateTime, "Webhook 日志") { RawBody = rawBody });
            if (source == _currentTaskRun)
                Volatile.Read(ref _logWatchdog)?.ReportActivity();
        }
    }

    private sealed class TaskRunCapture(string id, string name, long startedAt)
    {
        public string Id { get; } = id;
        public string Name { get; } = name;
        public long StartedAt { get; } = startedAt;
        public TimeSpan Duration { get; set; }
        public TaskState? State { get; set; }
        public List<LogEntryRecord> Logs { get; } = [];
    }
}

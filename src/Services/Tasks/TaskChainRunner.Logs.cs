namespace Game_Daily_Routine_Launcher;

internal sealed record TaskRunResult(GameTaskConfig Task, DateTime StartedAt, DateTime FinishedAt, TimeSpan Duration,
    TaskState State, IReadOnlyList<LogEntryRecord> Logs)
{
    public string Id => Task.Id;
    public string Name => Task.Name;
}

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
            _currentTaskRun = new TaskRunCapture(task, Clock.GetTimestamp(), Clock.GetLocalNow().DateTime);
            _taskRunCaptures.Add(_currentTaskRun);
        }
    }

    private void CompleteTaskRun(TaskState state)
    {
        lock (_taskLogGate)
        {
            var run = _currentTaskRun!;
            run.Duration = Clock.GetElapsedTime(run.StartTimestamp);
            run.FinishedAt = Clock.GetLocalNow().DateTime;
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
                .Select(run => new TaskRunResult(run.Task, run.StartedAt, run.FinishedAt, run.Duration,
                    run.State!.Value, run.Logs.ToArray()))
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
            var source = _taskRunCaptures.FindLast(run => string.Equals(run.Task.Id, taskId, StringComparison.OrdinalIgnoreCase));
            if (source is null)
                return;

            source.Logs.Add(new(Clock.GetLocalNow().DateTime, "Webhook 日志") { RawBody = rawBody });
            if (source == _currentTaskRun)
                Volatile.Read(ref _logWatchdog)?.ReportActivity();
        }
    }

    private sealed class TaskRunCapture(GameTaskConfig task, long startTimestamp, DateTime startedAt)
    {
        public GameTaskConfig Task { get; } = task;
        public long StartTimestamp { get; } = startTimestamp;
        public DateTime StartedAt { get; } = startedAt;
        public DateTime FinishedAt { get; set; }
        public TimeSpan Duration { get; set; }
        public TaskState? State { get; set; }
        public List<LogEntryRecord> Logs { get; } = [];
    }
}

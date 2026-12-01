namespace Game_Daily_Routine_Launcher;

internal sealed class AiSummaryResponseException : InvalidOperationException
{
    public AiSummaryResponseException(string message, bool retryable = false)
        : base(message)
    {
        Retryable = retryable;
    }

    public bool Retryable { get; }
}

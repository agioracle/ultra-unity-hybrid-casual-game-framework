namespace HCGF.Kernel.Results
{
    /// <summary>
    /// Five-state operational outcome semantics.
    /// Never collapse PendingRecovery into Failed or Completed.
    /// </summary>
    public enum OperationStatus : byte
    {
        Completed = 0,
        PendingRecovery = 1,
        Rejected = 2,
        Unavailable = 3,
        Cancelled = 4
    }
}

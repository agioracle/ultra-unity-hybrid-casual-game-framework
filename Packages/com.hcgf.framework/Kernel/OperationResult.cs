using System;

namespace HCGF.Kernel.Results
{
    public readonly struct OperationResult : IEquatable<OperationResult>
    {
        public OperationStatus Status { get; }
        public ErrorCode Reason { get; }
        public string Receipt { get; }

        public bool Succeeded => Status == OperationStatus.Completed;
        public bool IsPendingRecovery => Status == OperationStatus.PendingRecovery;
        public bool IsCancelled => Status == OperationStatus.Cancelled;

        public OperationResult(OperationStatus status, ErrorCode reason = default, string receipt = null)
        {
            Status = status;
            Reason = reason;
            Receipt = receipt ?? string.Empty;
        }

        public static OperationResult Completed(string receipt = null)
            => new OperationResult(OperationStatus.Completed, ErrorCode.None, receipt);

        public static OperationResult PendingRecovery(ErrorCode reason, string receipt = null)
            => new OperationResult(OperationStatus.PendingRecovery, reason.IsEmpty ? ErrorCode.Unknown : reason, receipt);

        public static OperationResult Rejected(ErrorCode reason, string receipt = null)
            => new OperationResult(OperationStatus.Rejected, reason.IsEmpty ? ErrorCode.Unknown : reason, receipt);

        public static OperationResult Unavailable(ErrorCode reason = default)
            => new OperationResult(OperationStatus.Unavailable, reason.IsEmpty ? ErrorCode.NotReady : reason);

        public static OperationResult Cancelled(ErrorCode reason = default)
            => new OperationResult(OperationStatus.Cancelled, reason.IsEmpty ? ErrorCode.Cancelled : reason);

        public bool Equals(OperationResult other)
            => Status == other.Status
               && Reason.Equals(other.Reason)
               && string.Equals(Receipt ?? string.Empty, other.Receipt ?? string.Empty, StringComparison.Ordinal);

        public override bool Equals(object obj) => obj is OperationResult other && Equals(other);
        public override int GetHashCode() => HashCode.Combine((int)Status, Reason, Receipt ?? string.Empty);
        public override string ToString()
            => string.IsNullOrEmpty(Receipt)
                ? $"{Status}({Reason})"
                : $"{Status}({Reason}, receipt={Receipt})";

        public static bool operator ==(OperationResult left, OperationResult right) => left.Equals(right);
        public static bool operator !=(OperationResult left, OperationResult right) => !left.Equals(right);
    }

    public readonly struct OperationResult<T>
    {
        public OperationStatus Status { get; }
        public T Value { get; }
        public ErrorCode Reason { get; }
        public string Receipt { get; }

        public bool Succeeded => Status == OperationStatus.Completed;
        public bool IsPendingRecovery => Status == OperationStatus.PendingRecovery;
        public bool IsCancelled => Status == OperationStatus.Cancelled;

        public OperationResult(OperationStatus status, T value = default, ErrorCode reason = default, string receipt = null)
        {
            Status = status;
            Value = value;
            Reason = reason;
            Receipt = receipt ?? string.Empty;
        }

        public static OperationResult<T> Completed(T value, string receipt = null)
            => new OperationResult<T>(OperationStatus.Completed, value, ErrorCode.None, receipt);

        public static OperationResult<T> PendingRecovery(ErrorCode reason, T partial = default, string receipt = null)
            => new OperationResult<T>(OperationStatus.PendingRecovery, partial, reason.IsEmpty ? ErrorCode.Unknown : reason, receipt);

        public static OperationResult<T> Rejected(ErrorCode reason, string receipt = null)
            => new OperationResult<T>(OperationStatus.Rejected, default, reason.IsEmpty ? ErrorCode.Unknown : reason, receipt);

        public static OperationResult<T> Unavailable(ErrorCode reason = default)
            => new OperationResult<T>(OperationStatus.Unavailable, default, reason.IsEmpty ? ErrorCode.NotReady : reason);

        public static OperationResult<T> Cancelled(ErrorCode reason = default)
            => new OperationResult<T>(OperationStatus.Cancelled, default, reason.IsEmpty ? ErrorCode.Cancelled : reason);

        public OperationResult WithoutValue() => new OperationResult(Status, Reason, Receipt);
    }
}

using System;

namespace HCGF.Kernel.Results
{
    /// <summary>
    /// Allocation-free canonical machine-readable reason code (lowercase snake_case).
    /// </summary>
    public readonly struct ErrorCode : IEquatable<ErrorCode>
    {
        public static readonly ErrorCode None = default;
        public static readonly ErrorCode Unknown = new ErrorCode("unknown");
        public static readonly ErrorCode InvalidArgument = new ErrorCode("invalid_argument");
        public static readonly ErrorCode NotReady = new ErrorCode("not_ready");
        public static readonly ErrorCode Disabled = new ErrorCode("disabled");
        public static readonly ErrorCode Busy = new ErrorCode("busy");
        public static readonly ErrorCode Cancelled = new ErrorCode("cancelled");
        public static readonly ErrorCode PolicySuppressed = new ErrorCode("policy_suppressed");
        public static readonly ErrorCode ConsentRequired = new ErrorCode("consent_required");
        public static readonly ErrorCode OwnerChanged = new ErrorCode("owner_changed");
        public static readonly ErrorCode SaveRecoveryRequired = new ErrorCode("save_recovery_required");
        public static readonly ErrorCode StorageCapacityExceeded = new ErrorCode("storage_capacity_exceeded");
        public static readonly ErrorCode ClockTampered = new ErrorCode("clock_tampered");
        public static readonly ErrorCode PlatformUnsupported = new ErrorCode("platform_unsupported");
        public static readonly ErrorCode NetworkUnavailable = new ErrorCode("network_unavailable");
        public static readonly ErrorCode VerificationFailed = new ErrorCode("verification_failed");
        public static readonly ErrorCode InsufficientBalance = new ErrorCode("insufficient_balance");
        public static readonly ErrorCode DuplicateOperation = new ErrorCode("duplicate_operation");
        public static readonly ErrorCode NotFound = new ErrorCode("not_found");
        public static readonly ErrorCode ConditionNotMet = new ErrorCode("condition_not_met");

        public string Code { get; }
        public bool IsEmpty => string.IsNullOrEmpty(Code);

        public ErrorCode(string code)
        {
            Code = string.IsNullOrWhiteSpace(code) ? string.Empty : code.Trim();
        }

        public bool Equals(ErrorCode other) => string.Equals(Code ?? string.Empty, other.Code ?? string.Empty, StringComparison.Ordinal);
        public override bool Equals(object obj) => obj is ErrorCode other && Equals(other);
        public override int GetHashCode() => StringComparer.Ordinal.GetHashCode(Code ?? string.Empty);
        public override string ToString() => Code ?? string.Empty;

        public static bool operator ==(ErrorCode left, ErrorCode right) => left.Equals(right);
        public static bool operator !=(ErrorCode left, ErrorCode right) => !left.Equals(right);
        public static implicit operator ErrorCode(string code) => new ErrorCode(code);
    }
}

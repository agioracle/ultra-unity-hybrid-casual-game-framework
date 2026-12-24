using System;

namespace HCGF.Kernel.Identity
{
    public readonly struct PlayerId : IEquatable<PlayerId>
    {
        public string Value { get; }
        public bool IsValid => !string.IsNullOrEmpty(Value);

        private PlayerId(string value) => Value = value;

        public static PlayerId Parse(string value)
        {
            if (!TryParse(value, out var id))
                throw new ArgumentException($"Invalid PlayerId: '{value}'.", nameof(value));
            return id;
        }

        public static bool TryParse(string value, out PlayerId id)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                id = default;
                return false;
            }
            var trimmed = value.Trim();
            if (trimmed.Length > 128 || !IsSafeToken(trimmed))
            {
                id = default;
                return false;
            }
            id = new PlayerId(trimmed);
            return true;
        }

        internal static bool IsSafeToken(string s)
        {
            for (var i = 0; i < s.Length; i++)
            {
                var c = s[i];
                var ok = (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') ||
                         (c >= '0' && c <= '9') || c == '_' || c == '-' || c == '.' || c == ':';
                if (!ok) return false;
            }
            return true;
        }

        public bool Equals(PlayerId other) => string.Equals(Value ?? string.Empty, other.Value ?? string.Empty, StringComparison.Ordinal);
        public override bool Equals(object obj) => obj is PlayerId other && Equals(other);
        public override int GetHashCode() => StringComparer.Ordinal.GetHashCode(Value ?? string.Empty);
        public override string ToString() => Value ?? string.Empty;
        public static bool operator ==(PlayerId left, PlayerId right) => left.Equals(right);
        public static bool operator !=(PlayerId left, PlayerId right) => !left.Equals(right);
    }

    public readonly struct OperationId : IEquatable<OperationId>
    {
        public string Value { get; }
        public bool IsValid => !string.IsNullOrEmpty(Value);

        private OperationId(string value) => Value = value;

        public static OperationId Parse(string value)
        {
            if (!TryParse(value, out var id))
                throw new ArgumentException($"Invalid OperationId: '{value}'.", nameof(value));
            return id;
        }

        public static bool TryParse(string value, out OperationId id)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                id = default;
                return false;
            }
            var trimmed = value.Trim();
            if (trimmed.Length > 160 || !PlayerId.IsSafeToken(trimmed))
            {
                id = default;
                return false;
            }
            id = new OperationId(trimmed);
            return true;
        }

        public static OperationId Compose(string domain, string uniqueKey)
            => Parse($"{domain}:{uniqueKey}");

        public bool Equals(OperationId other) => string.Equals(Value ?? string.Empty, other.Value ?? string.Empty, StringComparison.Ordinal);
        public override bool Equals(object obj) => obj is OperationId other && Equals(other);
        public override int GetHashCode() => StringComparer.Ordinal.GetHashCode(Value ?? string.Empty);
        public override string ToString() => Value ?? string.Empty;
        public static bool operator ==(OperationId left, OperationId right) => left.Equals(right);
        public static bool operator !=(OperationId left, OperationId right) => !left.Equals(right);
    }

    public readonly struct SessionEpoch : IEquatable<SessionEpoch>, IComparable<SessionEpoch>
    {
        public long Value { get; }
        public SessionEpoch(long value) => Value = value;
        public SessionEpoch Next() => new SessionEpoch(checked(Value + 1));

        public bool Equals(SessionEpoch other) => Value == other.Value;
        public int CompareTo(SessionEpoch other) => Value.CompareTo(other.Value);
        public override bool Equals(object obj) => obj is SessionEpoch other && Equals(other);
        public override int GetHashCode() => Value.GetHashCode();
        public override string ToString() => Value.ToString();
        public static bool operator ==(SessionEpoch left, SessionEpoch right) => left.Value == right.Value;
        public static bool operator !=(SessionEpoch left, SessionEpoch right) => left.Value != right.Value;
    }

    /// <summary>
    /// Enforces strict per-platform player isolation (App / WeChat / Douyin never cross-pollinate saves or orders).
    /// </summary>
    public readonly struct PlatformScope : IEquatable<PlatformScope>
    {
        public string GameId { get; }
        public string PlatformKey { get; }
        public PlayerId PlayerId { get; }

        public bool IsValid => !string.IsNullOrEmpty(GameId) && !string.IsNullOrEmpty(PlatformKey) && PlayerId.IsValid;
        public string StorageId => IsValid ? $"{GameId}__{PlatformKey}__{PlayerId.Value}" : string.Empty;

        public PlatformScope(string gameId, string platformKey, PlayerId playerId)
        {
            if (string.IsNullOrWhiteSpace(gameId) || !PlayerId.IsSafeToken(gameId.Trim()))
                throw new ArgumentException($"Invalid GameId: '{gameId}'.", nameof(gameId));
            if (string.IsNullOrWhiteSpace(platformKey) || !PlayerId.IsSafeToken(platformKey.Trim()))
                throw new ArgumentException($"Invalid PlatformKey: '{platformKey}'.", nameof(platformKey));
            if (!playerId.IsValid)
                throw new ArgumentException("PlayerId must be valid.", nameof(playerId));

            GameId = gameId.Trim().ToLowerInvariant();
            PlatformKey = platformKey.Trim().ToLowerInvariant();
            PlayerId = playerId;
        }

        public bool Equals(PlatformScope other)
            => string.Equals(GameId ?? string.Empty, other.GameId ?? string.Empty, StringComparison.Ordinal)
               && string.Equals(PlatformKey ?? string.Empty, other.PlatformKey ?? string.Empty, StringComparison.Ordinal)
               && PlayerId.Equals(other.PlayerId);

        public override bool Equals(object obj) => obj is PlatformScope other && Equals(other);
        public override int GetHashCode() => HashCode.Combine(GameId ?? string.Empty, PlatformKey ?? string.Empty, PlayerId);
        public override string ToString() => StorageId;
        public static bool operator ==(PlatformScope left, PlatformScope right) => left.Equals(right);
        public static bool operator !=(PlatformScope left, PlatformScope right) => !left.Equals(right);
    }
}

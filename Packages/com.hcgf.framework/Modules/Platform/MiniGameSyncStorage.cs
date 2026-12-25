using System;
using HCGF.Contracts.Save;

namespace HCGF.Platform
{
    public enum SyncStorageStatus : int
    {
        Ok = 0,
        NotFound = 1,
        Unsupported = -1,
        HostError = -2
    }

    public readonly struct SyncStorageResult
    {
        public SyncStorageStatus Status { get; }
        public string Value { get; }
        public SyncStorageResult(SyncStorageStatus status, string value = null)
        {
            Status = status;
            Value = value;
        }
    }

    public interface ISyncStorageBridge
    {
        SyncStorageResult GetString(string key);
        SyncStorageStatus SetString(string key, string value);
        SyncStorageStatus Remove(string key);
        long? GetRemainingBytes();
    }

    /// <summary>
    /// Pure-C# delegate bridge for MiniGame official SDK synchronous KV storage APIs
    /// (e.g. WeChatWASM.WX.Storage*Sync, TTSDK.TT.PlayerPrefs.*).
    /// Zero custom .jslib / P/Invoke; never coerces host exceptions into NotFound or Ok.
    /// </summary>
    public class DelegateSyncStorageBridge : ISyncStorageBridge
    {
        private readonly Func<string, bool> _hasKey;
        private readonly Func<string, string> _getString;
        private readonly Action<string, string> _setString;
        private readonly Action<string> _deleteKey;
        private readonly Func<long?> _getRemainingBytes;

        public DelegateSyncStorageBridge(
            Func<string, bool> hasKey = null,
            Func<string, string> getString = null,
            Action<string, string> setString = null,
            Action<string> deleteKey = null,
            Func<long?> getRemainingBytes = null)
        {
            _hasKey = hasKey;
            _getString = getString;
            _setString = setString;
            _deleteKey = deleteKey;
            _getRemainingBytes = getRemainingBytes;
        }

        public SyncStorageResult GetString(string key)
        {
            if (_getString == null)
                return new SyncStorageResult(SyncStorageStatus.Unsupported);

            var k = key ?? string.Empty;
            try
            {
                if (_hasKey != null && !_hasKey(k))
                    return new SyncStorageResult(SyncStorageStatus.NotFound);

                var val = _getString(k);
                if (val == null)
                    return new SyncStorageResult(SyncStorageStatus.NotFound);

                return new SyncStorageResult(SyncStorageStatus.Ok, val);
            }
            catch
            {
                return new SyncStorageResult(SyncStorageStatus.HostError);
            }
        }

        public SyncStorageStatus SetString(string key, string value)
        {
            if (_setString == null)
                return SyncStorageStatus.Unsupported;

            try
            {
                _setString(key ?? string.Empty, value ?? string.Empty);
                return SyncStorageStatus.Ok;
            }
            catch
            {
                return SyncStorageStatus.HostError;
            }
        }

        public SyncStorageStatus Remove(string key)
        {
            if (_deleteKey == null)
                return SyncStorageStatus.Unsupported;

            try
            {
                _deleteKey(key ?? string.Empty);
                return SyncStorageStatus.Ok;
            }
            catch
            {
                return SyncStorageStatus.HostError;
            }
        }

        public long? GetRemainingBytes()
        {
            if (_getRemainingBytes == null)
                return null;

            try
            {
                return _getRemainingBytes();
            }
            catch
            {
                return null;
            }
        }
    }

    /// <summary>
    /// Bridges MiniGame official SDK synchronous key-value storage (WeChatWASM.WX / TTSDK.TT) cleanly into
    /// HCGF's 4-bucket dual-slot A/B CRC32 ISaveBucketStore without single-JSON overwrite risk.
    /// </summary>
    public sealed class MiniGameSyncBucketStore : ISaveBucketStore
    {
        private readonly ISyncStorageBridge _bridge;

        public MiniGameSyncBucketStore(ISyncStorageBridge bridge)
        {
            _bridge = bridge ?? throw new ArgumentNullException(nameof(bridge));
        }

        public byte[] ReadSlotBytes(string scopeId, SaveBucket bucket, int slotIndex)
        {
            var res = _bridge.GetString(MakeKey(scopeId, bucket, slotIndex));
            if (res.Status == SyncStorageStatus.HostError)
                throw new System.IO.IOException($"MiniGame sync storage host read error for bucket {bucket} slot {slotIndex}.");
            if (res.Status != SyncStorageStatus.Ok || string.IsNullOrEmpty(res.Value))
                return null;
            try { return Convert.FromBase64String(res.Value); }
            catch (FormatException) { return null; }
        }

        public BucketWriteOutcome WriteSlotBytes(string scopeId, SaveBucket bucket, int slotIndex, ReadOnlySpan<byte> data)
        {
            var b64 = Convert.ToBase64String(data.ToArray());
            var st = _bridge.SetString(MakeKey(scopeId, bucket, slotIndex), b64);
            if (st == SyncStorageStatus.Ok) return BucketWriteOutcome.Succeeded;
            if (st == SyncStorageStatus.HostError) return BucketWriteOutcome.Indeterminate;
            return BucketWriteOutcome.Failed;
        }

        public void DeleteScope(string scopeId)
        {
            foreach (SaveBucket bucket in Enum.GetValues(typeof(SaveBucket)))
            {
                _bridge.Remove(MakeKey(scopeId, bucket, 0));
                _bridge.Remove(MakeKey(scopeId, bucket, 1));
            }
        }

        public long? GetRemainingCapacityBytes() => _bridge.GetRemainingBytes();

        private static string MakeKey(string scopeId, SaveBucket bucket, int slotIndex)
            => $"hcgf_{HashScope(scopeId)}_{(int)bucket}_s{slotIndex}";

        private static string HashScope(string scopeId)
        {
            var input = string.IsNullOrEmpty(scopeId) ? "default" : scopeId;
            using (var sha = System.Security.Cryptography.SHA256.Create())
            {
                var hash = sha.ComputeHash(System.Text.Encoding.UTF8.GetBytes(input));
                // 16 bytes (128-bit) hex digest: compact for MiniGame KV key limits, zero delimiter collision (user:1 vs user_1)
                var chars = new char[32];
                const string Hex = "0123456789abcdef";
                for (var i = 0; i < 16; i++)
                {
                    chars[i * 2] = Hex[hash[i] >> 4];
                    chars[i * 2 + 1] = Hex[hash[i] & 0xF];
                }
                return new string(chars);
            }
        }
    }
}

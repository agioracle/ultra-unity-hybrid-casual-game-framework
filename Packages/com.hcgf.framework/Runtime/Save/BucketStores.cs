using System;
using System.Collections.Generic;
using System.IO;
using HCGF.Contracts.Save;

namespace HCGF.Runtime.Save
{
    public sealed class InMemoryBucketStore : ISaveBucketStore
    {
        private readonly Dictionary<(string Scope, SaveBucket Bucket, int Slot), byte[]> _slots =
            new Dictionary<(string, SaveBucket, int), byte[]>();

        public BucketWriteOutcome NextWriteOutcome { get; set; } = BucketWriteOutcome.Succeeded;
        public long? SimulatedRemainingBytes { get; set; }

        public byte[] ReadSlotBytes(string scopeId, SaveBucket bucket, int slotIndex)
            => _slots.TryGetValue((scopeId, bucket, slotIndex), out var bytes) ? (byte[])bytes.Clone() : null;

        public BucketWriteOutcome WriteSlotBytes(string scopeId, SaveBucket bucket, int slotIndex, ReadOnlySpan<byte> data)
        {
            var outcome = NextWriteOutcome;
            if (outcome == BucketWriteOutcome.Failed)
                return BucketWriteOutcome.Failed;

            _slots[(scopeId, bucket, slotIndex)] = data.ToArray();
            return outcome;
        }

        public void CorruptSlotByte(string scopeId, SaveBucket bucket, int slotIndex, int byteOffsetFromEnd = 1)
        {
            if (_slots.TryGetValue((scopeId, bucket, slotIndex), out var bytes) && bytes.Length >= byteOffsetFromEnd)
                bytes[bytes.Length - byteOffsetFromEnd] ^= 0xFF;
        }

        public void DeleteScope(string scopeId)
        {
            var remove = new List<(string, SaveBucket, int)>();
            foreach (var k in _slots.Keys)
                if (string.Equals(k.Scope, scopeId, StringComparison.Ordinal))
                    remove.Add(k);
            foreach (var k in remove) _slots.Remove(k);
        }

        public long? GetRemainingCapacityBytes() => SimulatedRemainingBytes;
    }

    public sealed class FileBucketStore : ISaveBucketStore
    {
        private readonly string _rootDirectory;

        public FileBucketStore(string rootDirectory)
        {
            if (string.IsNullOrWhiteSpace(rootDirectory))
                throw new ArgumentException("Root directory is required.", nameof(rootDirectory));
            _rootDirectory = rootDirectory;
        }

        public byte[] ReadSlotBytes(string scopeId, SaveBucket bucket, int slotIndex)
        {
            var path = GetSlotPath(scopeId, bucket, slotIndex);
            return File.Exists(path) ? File.ReadAllBytes(path) : null;
        }

        public BucketWriteOutcome WriteSlotBytes(string scopeId, SaveBucket bucket, int slotIndex, ReadOnlySpan<byte> data)
        {
            try
            {
                var path = GetSlotPath(scopeId, bucket, slotIndex);
                var dir = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

                var tmp = path + ".tmp";
                using (var fs = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None))
                {
                    fs.Write(data.ToArray(), 0, data.Length);
                    fs.Flush(true);
                }

                if (File.Exists(path)) File.Delete(path);
                File.Move(tmp, path);
                return BucketWriteOutcome.Succeeded;
            }
            catch
            {
                return BucketWriteOutcome.Failed;
            }
        }

        public void DeleteScope(string scopeId)
        {
            var dir = Path.Combine(_rootDirectory, Sanitize(scopeId));
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
        }

        public long? GetRemainingCapacityBytes() => null;

        private string GetSlotPath(string scopeId, SaveBucket bucket, int slotIndex)
            => Path.Combine(_rootDirectory, Sanitize(scopeId), $"{bucket}.slot{slotIndex}.hcgf");

        private static string Sanitize(string s)
            => string.IsNullOrWhiteSpace(s) ? "default" : s.Replace('/', '_').Replace('\\', '_').Replace(':', '_');
    }
}

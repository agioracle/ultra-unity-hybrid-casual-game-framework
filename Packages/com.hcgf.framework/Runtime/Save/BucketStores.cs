using System;
using System.Buffers;
using System.Collections.Generic;
using System.IO;
using System.Text;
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
            if (outcome == BucketWriteOutcome.Failed || outcome == BucketWriteOutcome.CapacityExceeded)
                return outcome;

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
            var path = GetSlotPath(scopeId, bucket, slotIndex);
            var tmp = path + ".tmp";
            var tmpWritten = false;
            var rented = ArrayPool<byte>.Shared.Rent(Math.Max(1, data.Length));
            try
            {
                var dir = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

                data.CopyTo(rented);
                using (var fs = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None))
                {
                    fs.Write(rented, 0, data.Length);
                    fs.Flush(true);
                }
                tmpWritten = true;

                if (File.Exists(path))
                    File.Replace(tmp, path, null);
                else
                    File.Move(tmp, path);
                return BucketWriteOutcome.Succeeded;
            }
            catch
            {
                // If tmp was durably flushed and atomic swap failed/interrupted, report Indeterminate (never lie as clean Failed!)
                return tmpWritten ? BucketWriteOutcome.Indeterminate : BucketWriteOutcome.Failed;
            }
            finally
            {
                ArrayPool<byte>.Shared.Return(rented);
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
        {
            if (string.IsNullOrWhiteSpace(s)) return "default";
            var sb = new StringBuilder(Math.Min(s.Length, 48));
            for (var i = 0; i < s.Length && sb.Length < 48; i++)
            {
                var c = s[i];
                sb.Append((c >= 'a' && c <= 'z') || (c >= '0' && c <= '9') || c == '-' || c == '_'
                    ? c
                    : (c >= 'A' && c <= 'Z' ? char.ToLowerInvariant(c) : '_'));
            }
            var bytes = Encoding.UTF8.GetBytes(s);
            // Deterministic 128-bit avalanche hash (two independent 64-bit FNV-1a + SplitMix64 lanes,
            // zero System.Security.Cryptography dependency so minimal netstandard2.1/IL2CPP builds cleanly).
            ulong h1 = 14695981039346656037UL;
            ulong h2 = 0x9E3779B97F4A7C15UL;
            for (var i = 0; i < bytes.Length; i++)
            {
                h1 = (h1 ^ bytes[i]) * 1099511628211UL;
                h2 = (h2 ^ bytes[bytes.Length - 1 - i]) * 1099511628211UL;
                h2 ^= (h2 >> 33);
            }
            h1 ^= h1 >> 30; h1 *= 0xbf58476d1ce4e5b9UL; h1 ^= h1 >> 27; h1 *= 0x94d049bb133111ebUL; h1 ^= h1 >> 31;
            h2 ^= h2 >> 30; h2 *= 0xbf58476d1ce4e5b9UL; h2 ^= h2 >> 27; h2 *= 0x94d049bb133111ebUL; h2 ^= h2 >> 31;
            return sb.ToString() + "_" + h1.ToString("x16") + h2.ToString("x16");
        }
    }
}

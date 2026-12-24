using System;
using System.Buffers;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Text;
using HCGF.Contracts.Save;

namespace HCGF.Runtime.Save
{
    internal sealed class ByteArrayBufferWriter : IBufferWriter<byte>
    {
        private byte[] _buffer;
        private int _written;

        public ByteArrayBufferWriter(int initialCapacity = 1024)
        {
            _buffer = new byte[Math.Max(64, initialCapacity)];
        }

        public ReadOnlySpan<byte> WrittenSpan => new ReadOnlySpan<byte>(_buffer, 0, _written);
        public void Clear() => _written = 0;

        public void Advance(int count)
        {
            if (count < 0 || _written + count > _buffer.Length)
                throw new ArgumentOutOfRangeException(nameof(count));
            _written += count;
        }

        public Memory<byte> GetMemory(int sizeHint = 0)
        {
            EnsureCapacity(sizeHint);
            return new Memory<byte>(_buffer, _written, _buffer.Length - _written);
        }

        public Span<byte> GetSpan(int sizeHint = 0)
        {
            EnsureCapacity(sizeHint);
            return new Span<byte>(_buffer, _written, _buffer.Length - _written);
        }

        public byte[] ToArray()
        {
            var copy = new byte[_written];
            Buffer.BlockCopy(_buffer, 0, copy, 0, _written);
            return copy;
        }

        private void EnsureCapacity(int sizeHint)
        {
            var need = Math.Max(sizeHint, 1);
            if (_written + need <= _buffer.Length) return;
            var next = _buffer.Length;
            while (next < _written + need) next *= 2;
            Array.Resize(ref _buffer, next);
        }
    }

    internal readonly struct BucketRecordFrame
    {
        public string SaveKey { get; }
        public int SchemaVersion { get; }
        public byte[] Payload { get; }

        public BucketRecordFrame(string saveKey, int schemaVersion, byte[] payload)
        {
            SaveKey = saveKey;
            SchemaVersion = schemaVersion;
            Payload = payload ?? Array.Empty<byte>();
        }
    }

    internal readonly struct DecodedBucketFrame
    {
        public SaveBucket Bucket { get; }
        public long Sequence { get; }
        public List<BucketRecordFrame> Records { get; }

        public DecodedBucketFrame(SaveBucket bucket, long sequence, List<BucketRecordFrame> records)
        {
            Bucket = bucket;
            Sequence = sequence;
            Records = records;
        }
    }

    /// <summary>
    /// Binary dual-slot frame format:
    /// [0..3]  ASCII "HCGF" magic
    /// [4]     formatVersion (1)
    /// [5]     SaveBucket
    /// [6..13] int64 Sequence (LE)
    /// [14..17] int32 RecordCount (LE)
    /// [18..N-5] Records: [uint16 keyLen][UTF8 key][int32 schemaVer][int32 payloadLen][payload]
    /// [N-4..N-1] uint32 IEEE CRC32 (LE) over bytes [0..N-5]
    /// </summary>
    internal static class BucketFrameCodec
    {
        private const byte FormatVersion = 1;
        private const int HeaderSize = 18;
        private const int FooterSize = 4;

        public static void Encode(ByteArrayBufferWriter writer, SaveBucket bucket, long sequence, IReadOnlyList<BucketRecordFrame> records)
        {
            writer.Clear();
            var h = writer.GetSpan(HeaderSize);
            h[0] = (byte)'H';
            h[1] = (byte)'C';
            h[2] = (byte)'G';
            h[3] = (byte)'F';
            h[4] = FormatVersion;
            h[5] = (byte)bucket;
            BinaryPrimitives.WriteInt64LittleEndian(h.Slice(6, 8), sequence);
            BinaryPrimitives.WriteInt32LittleEndian(h.Slice(14, 4), records.Count);
            writer.Advance(HeaderSize);

            for (var i = 0; i < records.Count; i++)
            {
                var r = records[i];
                var keyBytes = Encoding.UTF8.GetBytes(r.SaveKey);
                var payload = r.Payload ?? Array.Empty<byte>();
                var s = writer.GetSpan(2 + keyBytes.Length + 8 + payload.Length);
                BinaryPrimitives.WriteUInt16LittleEndian(s, (ushort)keyBytes.Length);
                keyBytes.CopyTo(s.Slice(2));
                var off = 2 + keyBytes.Length;
                BinaryPrimitives.WriteInt32LittleEndian(s.Slice(off, 4), r.SchemaVersion);
                BinaryPrimitives.WriteInt32LittleEndian(s.Slice(off + 4, 4), payload.Length);
                payload.CopyTo(s.Slice(off + 8));
                writer.Advance(off + 8 + payload.Length);
            }

            var crc = Crc32.Compute(writer.WrittenSpan);
            var f = writer.GetSpan(FooterSize);
            BinaryPrimitives.WriteUInt32LittleEndian(f, crc);
            writer.Advance(FooterSize);
        }

        public static bool TryDecode(ReadOnlySpan<byte> frame, SaveBucket expectedBucket, out DecodedBucketFrame decoded)
        {
            decoded = default;
            if (frame.Length < HeaderSize + FooterSize) return false;
            if (frame[0] != (byte)'H' || frame[1] != (byte)'C' || frame[2] != (byte)'G' || frame[3] != (byte)'F')
                return false;
            if (frame[4] != FormatVersion || frame[5] != (byte)expectedBucket)
                return false;

            var storedCrc = BinaryPrimitives.ReadUInt32LittleEndian(frame.Slice(frame.Length - FooterSize, FooterSize));
            var body = frame.Slice(0, frame.Length - FooterSize);
            if (Crc32.Compute(body) != storedCrc)
                return false;

            var sequence = BinaryPrimitives.ReadInt64LittleEndian(body.Slice(6, 8));
            var count = BinaryPrimitives.ReadInt32LittleEndian(body.Slice(14, 4));
            if (count < 0 || count > 4096) return false;

            var records = new List<BucketRecordFrame>(count);
            var off = HeaderSize;
            for (var i = 0; i < count; i++)
            {
                if (off + 2 > body.Length) return false;
                var keyLen = BinaryPrimitives.ReadUInt16LittleEndian(body.Slice(off, 2));
                off += 2;
                if (off + keyLen + 8 > body.Length) return false;
                var key = Encoding.UTF8.GetString(body.Slice(off, keyLen));
                off += keyLen;
                var schemaVer = BinaryPrimitives.ReadInt32LittleEndian(body.Slice(off, 4));
                var payloadLen = BinaryPrimitives.ReadInt32LittleEndian(body.Slice(off + 4, 4));
                off += 8;
                if (payloadLen < 0 || off + payloadLen > body.Length) return false;
                var payload = body.Slice(off, payloadLen).ToArray();
                off += payloadLen;
                records.Add(new BucketRecordFrame(key, schemaVer, payload));
            }

            if (off != body.Length) return false;
            decoded = new DecodedBucketFrame(expectedBucket, sequence, records);
            return true;
        }
    }
}

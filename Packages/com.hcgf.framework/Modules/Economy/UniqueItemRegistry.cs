using System;
using System.Buffers;
using System.Collections.Generic;
using HCGF.Contracts.Save;

namespace HCGF.Economy
{
    /// <summary>
    /// Focused unique item instance registry with deduplication and timed expiration pruning.
    /// </summary>
    internal sealed class UniqueItemRegistry
    {
        private readonly List<UniqueItemInstance> _items = new List<UniqueItemInstance>();

        public IReadOnlyList<UniqueItemInstance> Items => _items;

        public bool Contains(string instanceId)
        {
            if (string.IsNullOrWhiteSpace(instanceId)) return false;
            for (var i = 0; i < _items.Count; i++)
                if (string.Equals(_items[i].InstanceId, instanceId, StringComparison.Ordinal))
                    return true;
            return false;
        }

        public bool TryAdd(string instanceId, string itemId, long expiresAtUtcMs)
        {
            if (string.IsNullOrWhiteSpace(instanceId) || string.IsNullOrWhiteSpace(itemId)) return false;
            if (Contains(instanceId)) return false;
            _items.Add(new UniqueItemInstance(instanceId, itemId, expiresAtUtcMs));
            return true;
        }

        public bool TryRemove(string instanceId, out string removedItemId)
        {
            for (var i = 0; i < _items.Count; i++)
            {
                if (string.Equals(_items[i].InstanceId, instanceId, StringComparison.Ordinal))
                {
                    removedItemId = _items[i].ItemId;
                    _items.RemoveAt(i);
                    return true;
                }
            }
            removedItemId = null;
            return false;
        }

        public List<string> PruneExpired(long nowUtcMs)
        {
            List<string> removed = null;
            for (var i = _items.Count - 1; i >= 0; i--)
            {
                if (_items[i].ExpiresAtUtcMs > 0 && _items[i].ExpiresAtUtcMs <= nowUtcMs)
                {
                    if (removed == null) removed = new List<string>();
                    removed.Add(_items[i].ItemId);
                    _items.RemoveAt(i);
                }
            }
            return removed;
        }

        public void Clear() => _items.Clear();

        public void Serialize(IBufferWriter<byte> w)
        {
            SaveBinaryIO.WriteInt32(w, _items.Count);
            for (var i = 0; i < _items.Count; i++)
            {
                SaveBinaryIO.WriteString(w, _items[i].InstanceId);
                SaveBinaryIO.WriteString(w, _items[i].ItemId);
                SaveBinaryIO.WriteInt64(w, _items[i].ExpiresAtUtcMs);
            }
        }

        public bool TryDeserialize(ReadOnlySpan<byte> p, ref int off)
        {
            _items.Clear();
            if (!SaveBinaryIO.TryReadInt32(p, ref off, out var uc)) return false;
            for (var i = 0; i < uc; i++)
            {
                if (!SaveBinaryIO.TryReadString(p, ref off, out var inst)) return false;
                if (!SaveBinaryIO.TryReadString(p, ref off, out var id)) return false;
                if (!SaveBinaryIO.TryReadInt64(p, ref off, out var exp)) return false;
                _items.Add(new UniqueItemInstance(inst, id, exp));
            }
            return true;
        }
    }
}

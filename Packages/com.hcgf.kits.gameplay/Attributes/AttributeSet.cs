using System;

namespace HCGF.Kit.Attributes
{
    public enum ModifierOp : byte
    {
        FlatAdd = 0,
        PercentAdd = 1,
        Multiplicative = 2
    }

    public struct AttributeModifier
    {
        public int AttributeId;
        public int SourceId;
        public ModifierOp Operation;
        public float Value;
        public float RemainingSeconds; // <= 0 means permanent
        public bool IsTimed;
    }

    /// <summary>
    /// Zero-GC RPG / Idle / Action attribute & timed-buff calculator.
    /// Formula: ((Base + Sum(FlatAdd)) * (1 + Sum(PercentAdd))) * Prod(Multiplicative), clamped to [Min, Max].
    /// </summary>
    public sealed class AttributeSet
    {
        private readonly float[] _base;
        private readonly float[] _min;
        private readonly float[] _max;
        private readonly float[] _cached;
        private readonly bool[] _dirty;
        private readonly AttributeModifier[] _modifiers;
        private int _modCount;

        public int AttributeCount => _base.Length;
        public int ActiveModifierCount => _modCount;

        public AttributeSet(int attributeCount, int maxModifiers = 64)
        {
            if (attributeCount <= 0) throw new ArgumentOutOfRangeException(nameof(attributeCount));
            if (maxModifiers <= 0) throw new ArgumentOutOfRangeException(nameof(maxModifiers));
            _base = new float[attributeCount];
            _min = new float[attributeCount];
            _max = new float[attributeCount];
            _cached = new float[attributeCount];
            _dirty = new bool[attributeCount];
            _modifiers = new AttributeModifier[maxModifiers];
            for (var i = 0; i < attributeCount; i++)
            {
                _min[i] = float.NegativeInfinity;
                _max[i] = float.PositiveInfinity;
                _dirty[i] = true;
            }
        }

        public void SetBase(int attributeId, float value, float minValue = float.NegativeInfinity, float maxValue = float.PositiveInfinity)
        {
            if ((uint)attributeId >= (uint)_base.Length) throw new ArgumentOutOfRangeException(nameof(attributeId));
            if (float.IsNaN(value) || float.IsInfinity(value)) throw new ArgumentOutOfRangeException(nameof(value));
            if (minValue > maxValue || float.IsNaN(minValue) || float.IsNaN(maxValue)) throw new ArgumentOutOfRangeException(nameof(minValue));
            _base[attributeId] = value;
            _min[attributeId] = minValue;
            _max[attributeId] = maxValue;
            _dirty[attributeId] = true;
        }

        public bool AddModifier(int attributeId, int sourceId, ModifierOp op, float value, float durationSeconds = 0f)
        {
            if ((uint)attributeId >= (uint)_base.Length || _modCount >= _modifiers.Length || float.IsNaN(value) || float.IsInfinity(value)) return false;
            _modifiers[_modCount++] = new AttributeModifier
            {
                AttributeId = attributeId,
                SourceId = sourceId,
                Operation = op,
                Value = value,
                RemainingSeconds = durationSeconds,
                IsTimed = durationSeconds > 0f
            };
            _dirty[attributeId] = true;
            return true;
        }

        public int RemoveBySource(int sourceId)
        {
            var removed = 0;
            for (var i = _modCount - 1; i >= 0; i--)
            {
                if (_modifiers[i].SourceId == sourceId)
                {
                    _dirty[_modifiers[i].AttributeId] = true;
                    _modifiers[i] = _modifiers[--_modCount];
                    removed++;
                }
            }
            return removed;
        }

        public int Tick(float deltaSeconds)
        {
            if (deltaSeconds <= 0f || _modCount == 0) return 0;
            var expired = 0;
            for (var i = _modCount - 1; i >= 0; i--)
            {
                if (!_modifiers[i].IsTimed) continue;
                _modifiers[i].RemainingSeconds -= deltaSeconds;
                if (_modifiers[i].RemainingSeconds <= 0f)
                {
                    _dirty[_modifiers[i].AttributeId] = true;
                    _modifiers[i] = _modifiers[--_modCount];
                    expired++;
                }
            }
            return expired;
        }

        public float GetValue(int attributeId)
        {
            if ((uint)attributeId >= (uint)_base.Length) throw new ArgumentOutOfRangeException(nameof(attributeId));
            if (!_dirty[attributeId]) return _cached[attributeId];

            var flat = 0f;
            var pct = 0f;
            var mult = 1f;
            for (var i = 0; i < _modCount; i++)
            {
                if (_modifiers[i].AttributeId != attributeId) continue;
                switch (_modifiers[i].Operation)
                {
                    case ModifierOp.FlatAdd: flat += _modifiers[i].Value; break;
                    case ModifierOp.PercentAdd: pct += _modifiers[i].Value; break;
                    case ModifierOp.Multiplicative: mult *= _modifiers[i].Value; break;
                }
            }
            var val = ((_base[attributeId] + flat) * (1f + pct)) * mult;
            if (val < _min[attributeId]) val = _min[attributeId];
            if (val > _max[attributeId]) val = _max[attributeId];
            _cached[attributeId] = val;
            _dirty[attributeId] = false;
            return val;
        }
    }
}

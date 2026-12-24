using System;

namespace HCGF.Kernel.Random
{
    public readonly struct RngSnapshot : IEquatable<RngSnapshot>
    {
        public ulong S0 { get; }
        public ulong S1 { get; }
        public RngSnapshot(ulong s0, ulong s1) { S0 = s0; S1 = s1; }

        public bool Equals(RngSnapshot other) => S0 == other.S0 && S1 == other.S1;
        public override bool Equals(object obj) => obj is RngSnapshot other && Equals(other);
        public override int GetHashCode() => HashCode.Combine(S0, S1);
        public static bool operator ==(RngSnapshot left, RngSnapshot right) => left.Equals(right);
        public static bool operator !=(RngSnapshot left, RngSnapshot right) => !left.Equals(right);
    }

    /// <summary>
    /// Zero-allocation deterministic Xoroshiro128++ PRNG with snapshot/restore for replayable gameplay & drops.
    /// </summary>
    public sealed class DeterministicRng
    {
        private ulong _s0;
        private ulong _s1;

        public DeterministicRng(ulong seed)
        {
            var z = seed;
            _s0 = SplitMix64(ref z);
            _s1 = SplitMix64(ref z);
            if (_s0 == 0 && _s1 == 0) _s1 = 0x9E3779B97F4A7C15UL;
        }

        public DeterministicRng(RngSnapshot snapshot)
        {
            _s0 = snapshot.S0;
            _s1 = snapshot.S1;
            if (_s0 == 0 && _s1 == 0) _s1 = 0x9E3779B97F4A7C15UL;
        }

        public RngSnapshot Capture() => new RngSnapshot(_s0, _s1);

        public void Restore(RngSnapshot snapshot)
        {
            _s0 = snapshot.S0;
            _s1 = snapshot.S1;
            if (_s0 == 0 && _s1 == 0) _s1 = 0x9E3779B97F4A7C15UL;
        }

        public ulong NextUInt64()
        {
            var s0 = _s0;
            var s1 = _s1;
            var result = RotateLeft(s0 + s1, 17) + s0;
            s1 ^= s0;
            _s0 = RotateLeft(s0, 49) ^ s1 ^ (s1 << 21);
            _s1 = RotateLeft(s1, 28);
            return result;
        }

        public int NextInt(int minInclusive, int maxExclusive)
        {
            if (maxExclusive <= minInclusive)
                throw new ArgumentOutOfRangeException(nameof(maxExclusive), "maxExclusive must be > minInclusive.");
            var range = (ulong)((long)maxExclusive - minInclusive);
            return (int)(minInclusive + (long)(NextUInt64() % range));
        }

        public double NextDouble01() => (NextUInt64() >> 11) * (1.0 / (1UL << 53));

        private static ulong RotateLeft(ulong x, int k) => (x << k) | (x >> (64 - k));

        private static ulong SplitMix64(ref ulong state)
        {
            var z = state += 0x9E3779B97F4A7C15UL;
            z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
            z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
            return z ^ (z >> 31);
        }
    }
}

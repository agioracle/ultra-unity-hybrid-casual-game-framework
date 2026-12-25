using System;

namespace HCGF.Kernel.Math
{
    public static class SafeMath
    {
        public static bool TryAdd(long a, long b, out long result)
        {
            if (b > 0 && a > long.MaxValue - b) { result = 0; return false; }
            if (b < 0 && a < long.MinValue - b) { result = 0; return false; }
            result = a + b;
            return true;
        }

        public static bool TrySub(long a, long b, out long result)
        {
            if (b < 0 && a > long.MaxValue + b) { result = 0; return false; }
            if (b > 0 && a < long.MinValue + b) { result = 0; return false; }
            result = a - b;
            return true;
        }

        public static bool TryMul(long a, long b, out long result)
        {
            if (a == 0 || b == 0) { result = 0; return true; }
            if (a > 0)
            {
                if (b > 0)
                {
                    if (a > long.MaxValue / b) { result = 0; return false; }
                }
                else
                {
                    if (b < long.MinValue / a) { result = 0; return false; }
                }
            }
            else
            {
                if (b > 0)
                {
                    if (a < long.MinValue / b) { result = 0; return false; }
                }
                else
                {
                    if (a == long.MinValue || b == long.MinValue || -a > long.MaxValue / -b) { result = 0; return false; }
                }
            }
            result = a * b;
            return true;
        }

        public static long SaturatingAdd(long a, long b)
        {
            if (b > 0 && a > long.MaxValue - b) return long.MaxValue;
            if (b < 0 && a < long.MinValue - b) return long.MinValue;
            return a + b;
        }

        public static long Clamp(long value, long min, long max)
        {
            if (min > max) throw new ArgumentOutOfRangeException(nameof(min), "min must be <= max.");
            if (value < min) return min;
            if (value > max) return max;
            return value;
        }
    }
}

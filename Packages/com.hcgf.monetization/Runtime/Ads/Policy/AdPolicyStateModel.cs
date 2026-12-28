using System;
using System.Buffers;
using HCGF.Contracts.Save;

namespace HCGF.Monetization.Ads.Policy
{
    /// <summary>
    /// Persisted daily ad cap and cooldown timestamps in SaveBucket.HotProgress so daily limits
    /// and post-rewarded suppression survive app restarts.
    /// </summary>
    [HCGF.Contracts.Modules.Preserve]
    public sealed class AdPolicyStateModel : ISaveableModel
    {
        public const string Key = "hcgf.monetization.ad_policy_state";
        public string SaveKey => Key;
        public int SchemaVersion => 1;
        public SaveBucket Bucket => SaveBucket.HotProgress;

        public long DailyBucketDay { get; private set; } = -1;
        public int DailyInterstitialCount { get; private set; }
        public long LastInterstitialUtcMs { get; private set; } = long.MinValue;
        public long LastRewardedUtcMs { get; private set; } = long.MinValue;

        public void EnsureDayBucket(ISaveBatch hotBatch, long day)
        {
            if (DailyBucketDay == day) return;
            hotBatch?.MarkDirty(this);
            DailyBucketDay = day;
            DailyInterstitialCount = 0;
        }

        public void RecordInterstitial(ISaveBatch hotBatch, long day, long utcMs)
        {
            hotBatch?.MarkDirty(this);
            if (DailyBucketDay != day)
            {
                DailyBucketDay = day;
                DailyInterstitialCount = 0;
            }
            DailyInterstitialCount++;
            LastInterstitialUtcMs = utcMs;
        }

        public void RecordRewarded(ISaveBatch hotBatch, long utcMs)
        {
            hotBatch?.MarkDirty(this);
            LastRewardedUtcMs = utcMs;
        }

        public void ResetToDefault()
        {
            DailyBucketDay = -1;
            DailyInterstitialCount = 0;
            LastInterstitialUtcMs = long.MinValue;
            LastRewardedUtcMs = long.MinValue;
        }

        public void Serialize(IBufferWriter<byte> w)
        {
            SaveBinaryIO.WriteInt64(w, DailyBucketDay);
            SaveBinaryIO.WriteInt32(w, DailyInterstitialCount);
            SaveBinaryIO.WriteInt64(w, LastInterstitialUtcMs);
            SaveBinaryIO.WriteInt64(w, LastRewardedUtcMs);
        }

        public void Deserialize(ReadOnlySpan<byte> p, int schemaVersion)
        {
            ResetToDefault();
            var off = 0;
            if (!SaveBinaryIO.TryReadInt64(p, ref off, out var day)) return;
            if (!SaveBinaryIO.TryReadInt32(p, ref off, out var count)) return;
            if (!SaveBinaryIO.TryReadInt64(p, ref off, out var lastInt)) return;
            if (!SaveBinaryIO.TryReadInt64(p, ref off, out var lastRew)) return;
            DailyBucketDay = day;
            DailyInterstitialCount = count < 0 ? 0 : count;
            LastInterstitialUtcMs = lastInt;
            LastRewardedUtcMs = lastRew;
        }
    }
}

using System;
using System.Buffers;
using System.Collections.Generic;
using HCGF.Contracts.Save;

namespace HCGF.Commerce.Ads
{
    public enum FrozenQuoteState : byte
    {
        Pending = 0,
        Fulfilled = 1,
        Unconfirmed = 2,
        Cancelled = 3
    }

    /// <summary>
    /// Frozen reward commitment persisted to CommercialLedger BEFORE dispatching a rewarded ad.
    /// Guarantees fulfillment honors the exact promised reward even if remote config changes mid-ad.
    /// </summary>
    public sealed class FrozenRewardQuote
    {
        public string OperationId { get; set; }
        public string Placement { get; set; }
        public string PolicyVersion { get; set; }
        public string BaseItemId { get; set; }
        public long BaseAmount { get; set; }
        public int MultiplierPercent { get; set; } = 100;
        public long ExtraAmount { get; set; }
        public FrozenQuoteState State { get; set; }

        public long ComputeTotalAmount()
        {
            var scaled = HCGF.Kernel.Math.SafeMath.TryMul(BaseAmount, MultiplierPercent, out var prod)
                ? prod / 100L
                : long.MaxValue;
            return HCGF.Kernel.Math.SafeMath.SaturatingAdd(scaled, ExtraAmount);
        }
    }

    public sealed class FrozenQuoteLedgerModel : ISaveableModel
    {
        public const string Key = "hcgf.commerce.frozen_quotes";
        private readonly List<FrozenRewardQuote> _quotes = new List<FrozenRewardQuote>();

        public string SaveKey => Key;
        public int SchemaVersion => 1;
        public SaveBucket Bucket => SaveBucket.CommercialLedger;
        public IReadOnlyList<FrozenRewardQuote> Quotes => _quotes;

        public FrozenRewardQuote Find(string operationId)
        {
            for (var i = 0; i < _quotes.Count; i++)
                if (string.Equals(_quotes[i].OperationId, operationId, StringComparison.Ordinal))
                    return _quotes[i];
            return null;
        }

        public void Freeze(ISaveBatch commercialBatch, FrozenRewardQuote quote)
        {
            if (commercialBatch.Bucket != SaveBucket.CommercialLedger)
                throw new InvalidOperationException("FrozenRewardQuote must persist in CommercialLedger.");
            if (Find(quote.OperationId) != null) return;
            commercialBatch.MarkDirty(this);
            _quotes.Add(quote);
        }

        public void UpdateState(ISaveBatch commercialBatch, string operationId, FrozenQuoteState state)
        {
            if (commercialBatch.Bucket != SaveBucket.CommercialLedger)
                throw new InvalidOperationException("FrozenRewardQuote state must persist in CommercialLedger.");
            var q = Find(operationId);
            if (q == null || q.State == state) return;
            commercialBatch.MarkDirty(this);
            q.State = state;
            PruneOldCompletedQuotes();
        }

        private void PruneOldCompletedQuotes()
        {
            // NEVER prune Pending or Unconfirmed quotes — only terminal Fulfilled / Cancelled entries!
            const int maxCompleted = 64;
            var completedCount = 0;
            for (var i = 0; i < _quotes.Count; i++)
                if (IsPrunableTerminal(_quotes[i].State)) completedCount++;

            var excess = completedCount - maxCompleted;
            for (var i = 0; i < _quotes.Count && excess > 0;)
            {
                if (IsPrunableTerminal(_quotes[i].State))
                {
                    _quotes.RemoveAt(i);
                    excess--;
                }
                else i++;
            }
        }

        private static bool IsPrunableTerminal(FrozenQuoteState state)
            => state == FrozenQuoteState.Fulfilled || state == FrozenQuoteState.Cancelled;

        public void ResetToDefault() => _quotes.Clear();

        public void Serialize(IBufferWriter<byte> w)
        {
            SaveBinaryIO.WriteInt32(w, _quotes.Count);
            for (var i = 0; i < _quotes.Count; i++)
            {
                var q = _quotes[i];
                SaveBinaryIO.WriteString(w, q.OperationId);
                SaveBinaryIO.WriteString(w, q.Placement);
                SaveBinaryIO.WriteString(w, q.PolicyVersion);
                SaveBinaryIO.WriteString(w, q.BaseItemId);
                SaveBinaryIO.WriteInt64(w, q.BaseAmount);
                SaveBinaryIO.WriteInt32(w, q.MultiplierPercent);
                SaveBinaryIO.WriteInt64(w, q.ExtraAmount);
                SaveBinaryIO.WriteByte(w, (byte)q.State);
            }
        }

        public void Deserialize(ReadOnlySpan<byte> p, int schemaVersion)
        {
            ResetToDefault();
            var off = 0;
            if (!SaveBinaryIO.TryReadInt32(p, ref off, out var count) || count < 0) return;
            for (var i = 0; i < count; i++)
            {
                if (!SaveBinaryIO.TryReadString(p, ref off, out var opId)) break;
                if (!SaveBinaryIO.TryReadString(p, ref off, out var placement)) break;
                if (!SaveBinaryIO.TryReadString(p, ref off, out var policyVer)) break;
                if (!SaveBinaryIO.TryReadString(p, ref off, out var itemId)) break;
                if (!SaveBinaryIO.TryReadInt64(p, ref off, out var baseAmt)) break;
                if (!SaveBinaryIO.TryReadInt32(p, ref off, out var mult)) break;
                if (!SaveBinaryIO.TryReadInt64(p, ref off, out var extra)) break;
                if (!SaveBinaryIO.TryReadByte(p, ref off, out var st)) break;

                _quotes.Add(new FrozenRewardQuote
                {
                    OperationId = opId,
                    Placement = placement,
                    PolicyVersion = policyVer,
                    BaseItemId = itemId,
                    BaseAmount = baseAmt,
                    MultiplierPercent = mult,
                    ExtraAmount = extra,
                    State = (FrozenQuoteState)st
                });
            }
        }
    }

    /// <summary>
    /// Persisted daily ad cap and cooldown timestamps in HotProgress so daily limits
    /// and post-rewarded suppression survive app restarts.
    /// </summary>
    public sealed class AdPolicyStateModel : ISaveableModel
    {
        public const string Key = "hcgf.commerce.ad_policy_state";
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

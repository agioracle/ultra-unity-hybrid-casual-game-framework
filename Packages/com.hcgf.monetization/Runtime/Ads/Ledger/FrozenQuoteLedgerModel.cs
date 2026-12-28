using System;
using System.Buffers;
using System.Collections.Generic;
using HCGF.Contracts.Economy;
using HCGF.Contracts.Save;
using HCGF.Kernel.Math;

namespace HCGF.Monetization.Ads.Ledger
{
    public enum FrozenQuoteState : byte
    {
        Pending = 0,
        Fulfilled = 1,
        Unconfirmed = 2,
        Cancelled = 3
    }

    /// <summary>
    /// Frozen multi-item reward commitment persisted to SaveBucket.CommercialLedger BEFORE dispatching
    /// a rewarded ad. Guarantees fulfillment honors the exact promised bundle even if remote config
    /// changes mid-ad or the app restarts.
    /// </summary>
    public sealed class FrozenRewardQuote
    {
        public string OperationId { get; set; }
        public string Placement { get; set; }
        public string PolicyVersion { get; set; }
        public List<ItemAmount> Items { get; set; } = new List<ItemAmount>();
        public FrozenQuoteState State { get; set; }

        public static FrozenRewardQuote FromRequest(
            string operationId,
            string placement,
            string policyVersion,
            RewardSpec baseReward,
            int multiplierPercent,
            RewardSpec bonusReward)
        {
            var merged = new Dictionary<(string ItemId, AssetAuthority Authority, CurrencyOrigin Origin), long>();
            var order = new List<(string ItemId, AssetAuthority Authority, CurrencyOrigin Origin)>();

            void AddScaled(ItemAmount item, int mult)
            {
                var scaled = SafeMath.TryMul(item.Amount, mult, out var prod) ? prod / 100L : long.MaxValue;
                if (scaled <= 0) return;
                var key = (item.ItemId, item.Authority, item.Origin);
                if (!merged.TryGetValue(key, out var cur))
                {
                    order.Add(key);
                    merged[key] = scaled;
                }
                else
                {
                    merged[key] = SafeMath.SaturatingAdd(cur, scaled);
                }
            }

            if (baseReward != null)
            {
                for (var i = 0; i < baseReward.Items.Count; i++)
                    AddScaled(baseReward.Items[i], multiplierPercent <= 0 ? 100 : multiplierPercent);
            }
            if (bonusReward != null)
            {
                for (var i = 0; i < bonusReward.Items.Count; i++)
                    AddScaled(bonusReward.Items[i], 100);
            }

            var items = new List<ItemAmount>(order.Count);
            for (var i = 0; i < order.Count; i++)
            {
                var k = order[i];
                items.Add(new ItemAmount(k.ItemId, merged[k], k.Authority, k.Origin));
            }

            return new FrozenRewardQuote
            {
                OperationId = operationId ?? string.Empty,
                Placement = placement ?? string.Empty,
                PolicyVersion = policyVersion ?? "policy-v1",
                Items = items,
                State = FrozenQuoteState.Pending
            };
        }

        public RewardSpec ToRewardSpec()
            => Items == null || Items.Count == 0 ? null : new RewardSpec(Items.ToArray());
    }

    [HCGF.Contracts.Modules.Preserve]
    public sealed class FrozenQuoteLedgerModel : ISaveableModel
    {
        public const string Key = "hcgf.monetization.frozen_quotes";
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
            if (commercialBatch == null) throw new ArgumentNullException(nameof(commercialBatch));
            if (commercialBatch.Bucket != SaveBucket.CommercialLedger)
                throw new InvalidOperationException("FrozenRewardQuote must persist in CommercialLedger.");
            if (Find(quote.OperationId) != null) return;
            commercialBatch.MarkDirty(this);
            _quotes.Add(quote);
        }

        public void UpdateState(ISaveBatch commercialBatch, string operationId, FrozenQuoteState state)
        {
            if (commercialBatch == null) throw new ArgumentNullException(nameof(commercialBatch));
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
            // Never prune Pending or Unconfirmed quotes — only terminal Fulfilled / Cancelled entries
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
                SaveBinaryIO.WriteByte(w, (byte)q.State);
                SaveBinaryIO.WriteInt32(w, q.Items.Count);
                for (var j = 0; j < q.Items.Count; j++)
                {
                    var item = q.Items[j];
                    SaveBinaryIO.WriteString(w, item.ItemId);
                    SaveBinaryIO.WriteInt64(w, item.Amount);
                    SaveBinaryIO.WriteByte(w, (byte)item.Authority);
                    SaveBinaryIO.WriteByte(w, (byte)item.Origin);
                }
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
                if (!SaveBinaryIO.TryReadByte(p, ref off, out var st)) break;
                if (!SaveBinaryIO.TryReadInt32(p, ref off, out var ic) || ic < 0) break;

                var items = new List<ItemAmount>(ic);
                for (var j = 0; j < ic; j++)
                {
                    if (!SaveBinaryIO.TryReadString(p, ref off, out var itemId)) break;
                    if (!SaveBinaryIO.TryReadInt64(p, ref off, out var amt)) break;
                    if (!SaveBinaryIO.TryReadByte(p, ref off, out var auth)) break;
                    if (!SaveBinaryIO.TryReadByte(p, ref off, out var orig)) break;
                    if (amt > 0 && !string.IsNullOrWhiteSpace(itemId))
                        items.Add(new ItemAmount(itemId, amt, (AssetAuthority)auth, (CurrencyOrigin)orig));
                }

                _quotes.Add(new FrozenRewardQuote
                {
                    OperationId = opId,
                    Placement = placement,
                    PolicyVersion = policyVer,
                    State = (FrozenQuoteState)st,
                    Items = items
                });
            }
        }
    }
}

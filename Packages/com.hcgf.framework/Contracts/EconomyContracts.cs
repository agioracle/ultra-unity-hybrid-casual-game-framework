using System;
using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using HCGF.Contracts.Save;
using HCGF.Kernel.Identity;
using HCGF.Kernel.Math;
using HCGF.Kernel.Results;

namespace HCGF.Contracts.Economy
{
    public enum AssetAuthority : byte
    {
        Local = 0,
        Authoritative = 1
    }

    public enum CurrencyOrigin : byte
    {
        Free = 0,
        Paid = 1
    }

    public enum SpendOrder : byte
    {
        FreeFirst = 0,
        PaidFirst = 1,
        FreeOnly = 2,
        PaidOnly = 3
    }

    public readonly struct DualBalance
    {
        public long Free { get; }
        public long Paid { get; }
        public long Total => SafeMath.SaturatingAdd(Free, Paid);

        public DualBalance(long free, long paid)
        {
            Free = free < 0 ? 0 : free;
            Paid = paid < 0 ? 0 : paid;
        }
    }

    public readonly struct ItemAmount : IEquatable<ItemAmount>
    {
        public string ItemId { get; }
        public long Amount { get; }
        public AssetAuthority Authority { get; }
        public CurrencyOrigin Origin { get; }

        public ItemAmount(
            string itemId,
            long amount,
            AssetAuthority authority = AssetAuthority.Local,
            CurrencyOrigin origin = CurrencyOrigin.Free)
        {
            if (string.IsNullOrWhiteSpace(itemId))
                throw new ArgumentException("ItemId is required.", nameof(itemId));
            if (amount <= 0)
                throw new ArgumentOutOfRangeException(nameof(amount), "Amount must be positive.");
            ItemId = itemId;
            Amount = amount;
            Authority = authority;
            Origin = origin;
        }

        public bool Equals(ItemAmount other)
            => Amount == other.Amount && Authority == other.Authority && Origin == other.Origin &&
               string.Equals(ItemId ?? string.Empty, other.ItemId ?? string.Empty, StringComparison.Ordinal);

        public override bool Equals(object obj) => obj is ItemAmount other && Equals(other);
        public override int GetHashCode() => HashCode.Combine(ItemId ?? string.Empty, Amount, (int)Authority, (int)Origin);
        public static bool operator ==(ItemAmount left, ItemAmount right) => left.Equals(right);
        public static bool operator !=(ItemAmount left, ItemAmount right) => !left.Equals(right);
    }

    public sealed class RewardSpec
    {
        public IReadOnlyList<ItemAmount> Items { get; }

        public RewardSpec(params ItemAmount[] items)
        {
            Items = items ?? Array.Empty<ItemAmount>();
        }

        public RewardSpec(IReadOnlyList<ItemAmount> items)
        {
            Items = items ?? Array.Empty<ItemAmount>();
        }

        public static RewardSpec Local(string itemId, long amount)
            => new RewardSpec(new ItemAmount(itemId, amount, AssetAuthority.Local, CurrencyOrigin.Free));

        public static RewardSpec PaidLocal(string itemId, long amount)
            => new RewardSpec(new ItemAmount(itemId, amount, AssetAuthority.Local, CurrencyOrigin.Paid));
    }

    /// <summary>Concise L0 builder for local rewards.</summary>
    public static class Reward
    {
        public static RewardSpec Of(string itemId, long amount)
            => RewardSpec.Local(itemId, amount);

        public static RewardSpec Paid(string itemId, long amount)
            => RewardSpec.PaidLocal(itemId, amount);

        public static RewardSpec Bundle(params ItemAmount[] items)
            => new RewardSpec(items);
    }

    /// <summary>
    /// L0 business-facing economy facade aggregating balance queries, idempotent grants,
    /// spending, and single-batch atomic exchanges behind one intuitive contract.
    /// </summary>
    public interface IWallet : IEconomyQueryPort
    {
        long Get(string itemId);
        DualBalance GetDual(string itemId);
        bool Has(string itemId, long amount, SpendOrder order = SpendOrder.FreeFirst);
        OperationResult Grant(string itemId, long amount, string reason = null, string idempotencyKey = null);
        OperationResult Grant(RewardSpec reward, string reason = null, string idempotencyKey = null);
        OperationResult Spend(string itemId, long amount, SpendOrder order = SpendOrder.FreeFirst, string reason = null, string idempotencyKey = null);
        OperationResult Exchange(
            string costItemId,
            long costAmount,
            string rewardItemId,
            long rewardAmount,
            SpendOrder spendOrder = SpendOrder.FreeFirst,
            string reason = null,
            string idempotencyKey = null);
        OperationResult Exchange(
            IReadOnlyList<ItemAmount> costs,
            RewardSpec reward,
            SpendOrder spendOrder = SpendOrder.FreeFirst,
            string reason = null,
            string idempotencyKey = null);
    }

    public interface IEconomyQueryPort
    {
        DualBalance GetBalance(string itemId);
        long GetTotal(string itemId);
    }

    public interface IRewardFulfillmentPort
    {
        OperationResult PrepareGrantLocal(ISaveBatch hotProgressBatch, RewardSpec reward, string source, OperationId operationId);
    }

    /// <summary>Atomic single-batch spend + grant exchange port for Opportunities and shops.</summary>
    public interface IEconomyExchangePort
    {
        OperationResult TryAtomicExchange(
            IReadOnlyList<ItemAmount> costs,
            SpendOrder spendOrder,
            RewardSpec reward,
            string source,
            OperationId operationId);
    }

    /// <summary>Optional companion to IRewardFulfillmentPort, sharing the caller's HotProgress batch.</summary>
    public interface ILocalRefundPort
    {
        OperationResult PrepareRefund(ISaveBatch hotProgressBatch, RewardSpec localPaid, OperationId refundId);
    }

    /// <summary>Paid-balance refund clawback port.</summary>
    public interface IEconomyClawbackPort
    {
        OperationResult<long> ClawbackPaid(string itemId, long amount, string source, OperationId revocationId);
    }

    /// <summary>
    /// Authoritative remote fulfillment port for server-owned assets (AssetAuthority.Authoritative).
    /// </summary>
    public interface IRemoteRewardFulfillmentPort
    {
        UniTask<OperationResult> FulfillAuthoritativeAsync(RewardSpec reward, string source, OperationId operationId, CancellationToken ct = default);
    }
}

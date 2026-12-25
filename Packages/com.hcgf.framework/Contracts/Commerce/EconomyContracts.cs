using System;
using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using HCGF.Contracts.Save;
using HCGF.Kernel.Identity;
using HCGF.Kernel.Results;

namespace HCGF.Contracts.Economy
{
    public enum AssetAuthority : byte
    {
        Local = 0,
        Authoritative = 1
    }

    public readonly struct ItemAmount : IEquatable<ItemAmount>
    {
        public string ItemId { get; }
        public long Amount { get; }
        public AssetAuthority Authority { get; }

        public ItemAmount(string itemId, long amount, AssetAuthority authority = AssetAuthority.Local)
        {
            if (string.IsNullOrWhiteSpace(itemId))
                throw new ArgumentException("ItemId is required.", nameof(itemId));
            if (amount <= 0)
                throw new ArgumentOutOfRangeException(nameof(amount), "Amount must be positive.");
            ItemId = itemId;
            Amount = amount;
            Authority = authority;
        }

        public bool Equals(ItemAmount other)
            => Amount == other.Amount && Authority == other.Authority &&
               string.Equals(ItemId ?? string.Empty, other.ItemId ?? string.Empty, StringComparison.Ordinal);

        public override bool Equals(object obj) => obj is ItemAmount other && Equals(other);
        public override int GetHashCode() => HashCode.Combine(ItemId ?? string.Empty, Amount, (int)Authority);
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

        public static RewardSpec Local(string itemId, long amount)
            => new RewardSpec(new ItemAmount(itemId, amount, AssetAuthority.Local));
    }

    public interface IRewardFulfillmentPort
    {
        OperationResult PrepareGrantLocal(ISaveBatch hotProgressBatch, RewardSpec reward, string source, OperationId operationId);
    }

    /// <summary>
    /// Authoritative remote fulfillment port for server-owned assets (AssetAuthority.Authoritative, Ch 12.1).
    /// </summary>
    public interface IRemoteRewardFulfillmentPort
    {
        UniTask<OperationResult> FulfillAuthoritativeAsync(RewardSpec reward, string source, OperationId operationId, CancellationToken ct = default);
    }
}

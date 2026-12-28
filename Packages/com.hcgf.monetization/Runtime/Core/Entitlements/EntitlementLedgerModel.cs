using System;
using System.Buffers;
using System.Collections.Generic;
using HCGF.Contracts.Monetization;
using HCGF.Contracts.Save;
using HCGF.Kernel.Identity;

namespace HCGF.Monetization.Core.Entitlements
{
    /// <summary>
    /// Durable entitlement &amp; idempotent revocation ledger persisted in SaveBucket.CommercialLedger.
    /// Exposes IEntitlementQuery so Ads, UI, and Gameplay observe entitlements (e.g. no_ads) without
    /// coupling to Purchases.
    /// </summary>
    [HCGF.Contracts.Modules.Preserve]
    public sealed class EntitlementLedgerModel : ISaveableModel, IEntitlementQuery
    {
        public const string Key = "hcgf.monetization.entitlements";
        private readonly HashSet<string> _entitlements = new HashSet<string>(StringComparer.Ordinal);
        private readonly HashSet<string> _revocations = new HashSet<string>(StringComparer.Ordinal);

        public string SaveKey => Key;
        public int SchemaVersion => 1;
        public SaveBucket Bucket => SaveBucket.CommercialLedger;
        public IReadOnlyCollection<string> ActiveEntitlements => _entitlements;

        public event Action<string, bool> EntitlementChanged;
        public event Action EntitlementsReloaded;

        public bool HasEntitlement(string entitlementId)
            => !string.IsNullOrWhiteSpace(entitlementId) && _entitlements.Contains(entitlementId);

        public bool Grant(ISaveBatch commercialBatch, string entitlementId)
        {
            if (commercialBatch == null) throw new ArgumentNullException(nameof(commercialBatch));
            if (commercialBatch.Bucket != SaveBucket.CommercialLedger)
                throw new InvalidOperationException("EntitlementLedgerModel must mutate in CommercialLedger.");
            if (string.IsNullOrWhiteSpace(entitlementId) || _entitlements.Contains(entitlementId))
                return false;

            commercialBatch.MarkDirty(this);
            _entitlements.Add(entitlementId);
            return true;
        }

        public bool Revoke(ISaveBatch commercialBatch, string entitlementId, OperationId revocationId)
        {
            if (commercialBatch == null) throw new ArgumentNullException(nameof(commercialBatch));
            if (commercialBatch.Bucket != SaveBucket.CommercialLedger)
                throw new InvalidOperationException("EntitlementLedgerModel must mutate in CommercialLedger.");
            if (!revocationId.IsValid || _revocations.Contains(revocationId.Value))
                return false;

            commercialBatch.MarkDirty(this);
            _revocations.Add(revocationId.Value);
            if (!string.IsNullOrWhiteSpace(entitlementId))
                _entitlements.Remove(entitlementId);
            return true;
        }

        internal void NotifyChanged(string entitlementId, bool isActive)
        {
            if (!string.IsNullOrWhiteSpace(entitlementId))
                EntitlementChanged?.Invoke(entitlementId, isActive);
        }

        public void ResetToDefault()
        {
            _entitlements.Clear();
            _revocations.Clear();
            EntitlementsReloaded?.Invoke();
        }

        public void Serialize(IBufferWriter<byte> w)
        {
            SaveBinaryIO.WriteInt32(w, _entitlements.Count);
            foreach (var e in _entitlements) SaveBinaryIO.WriteString(w, e);
            SaveBinaryIO.WriteInt32(w, _revocations.Count);
            foreach (var r in _revocations) SaveBinaryIO.WriteString(w, r);
        }

        public void Deserialize(ReadOnlySpan<byte> p, int schemaVersion)
        {
            _entitlements.Clear();
            _revocations.Clear();
            var off = 0;
            if (SaveBinaryIO.TryReadInt32(p, ref off, out var ec))
            {
                for (var i = 0; i < ec; i++)
                    if (SaveBinaryIO.TryReadString(p, ref off, out var e)) _entitlements.Add(e);
                if (SaveBinaryIO.TryReadInt32(p, ref off, out var rc))
                {
                    for (var i = 0; i < rc; i++)
                        if (SaveBinaryIO.TryReadString(p, ref off, out var r)) _revocations.Add(r);
                }
            }
            EntitlementsReloaded?.Invoke();
        }
    }
}

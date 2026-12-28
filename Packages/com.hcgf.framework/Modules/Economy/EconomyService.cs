using System;
using System.Collections.Generic;
using HCGF.Contracts.Economy;
using HCGF.Contracts.Modules;
using HCGF.Contracts.Save;
using HCGF.Kernel.Identity;
using HCGF.Kernel.Results;
using HCGF.Kernel.Time;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
using HCGF.Contracts.Debug;
#endif

[assembly: HcgfModuleAssembly]

namespace HCGF.Economy
{
    /// <summary>
    /// High-level L1 transactional Economy facade implementing IEconomyQueryPort, IEconomyExchangePort,
    /// and IEconomyClawbackPort over SaveService + LocalClaimLedger + DualLedgerInventoryModel.
    /// </summary>
    public sealed class EconomyService : IEconomyQueryPort, IEconomyExchangePort, IEconomyClawbackPort, IDisposable
    {
        private readonly ISaveService _save;
        private readonly DualLedgerInventoryModel _inventory;
        private readonly ILocalClaimLedger _claims;
        private readonly IClock _clock;

        public EconomyService(ISaveService save, DualLedgerInventoryModel inventory, ILocalClaimLedger claims = null, IClock clock = null)
        {
            _save = save ?? throw new ArgumentNullException(nameof(save));
            _inventory = inventory ?? throw new ArgumentNullException(nameof(inventory));
            _claims = claims;
            _clock = clock;
        }

        public void Dispose()
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            // A secondary wallet must not disconnect the active game's inspector.
            if (HcgfLiveDiagnosticsBridge.QueryEconomyLedger == _inventory.ReadDiagnosticsLedger)
                HcgfLiveDiagnosticsBridge.QueryEconomyLedger = null;
#endif
        }

        public DualBalance GetBalance(string itemId) => _inventory.GetBalance(itemId);
        public long GetTotal(string itemId) => _inventory.GetTotal(itemId);

        public OperationResult GrantIdempotent(string itemId, long amount, bool isPaid, string source, OperationId opId)
        {
            if (string.IsNullOrWhiteSpace(itemId) || amount <= 0 || !opId.IsValid)
                return OperationResult.Rejected(ErrorCode.InvalidArgument);
            if (_claims != null && _claims.HasClaimed(opId))
                return OperationResult.Completed(opId.Value);

            using (var batch = _save.BeginBatch(SaveBucket.HotProgress))
            {
                if (_claims != null && !_claims.TryReserveOnce(batch, opId))
                    return OperationResult.Completed(opId.Value);
                _inventory.Grant(batch, itemId, amount, isPaid, source, opId, _clock?.UtcNowMilliseconds ?? 0L);
                return _save.Commit(batch).ToOperationResult(opId.Value);
            }
        }

        public OperationResult TrySpend(IReadOnlyList<ItemAmount> costs, SpendOrder order, string source, OperationId opId)
        {
            if (costs == null || costs.Count == 0 || !opId.IsValid)
                return OperationResult.Rejected(ErrorCode.InvalidArgument);
            for (var i = 0; i < costs.Count; i++)
                if (costs[i].Authority != AssetAuthority.Local || costs[i].Amount <= 0)
                    return OperationResult.Rejected(ErrorCode.InvalidArgument);
            if (_claims != null && _claims.HasClaimed(opId))
                return OperationResult.Completed(opId.Value);

            using (var batch = _save.BeginBatch(SaveBucket.HotProgress))
            {
                if (_claims != null && !_claims.TryReserveOnce(batch, opId))
                    return OperationResult.Completed(opId.Value);
                if (!_inventory.TrySpendBundle(batch, costs, order, source, opId, _clock?.UtcNowMilliseconds ?? 0L))
                    return OperationResult.Rejected(ErrorCode.InsufficientBalance);
                return _save.Commit(batch).ToOperationResult(opId.Value);
            }
        }

        /// <summary>
        /// Single-batch atomic spend + grant exchange: if spend fails or commit fails, neither balance mutates.
        /// Eliminates split-commit currency loss bugs in Opportunities and in-game shops.
        /// </summary>
        public OperationResult TryAtomicExchange(
            IReadOnlyList<ItemAmount> costs,
            SpendOrder spendOrder,
            RewardSpec reward,
            string source,
            OperationId operationId)
        {
            if (costs == null || costs.Count == 0 || !operationId.IsValid)
                return OperationResult.Rejected(ErrorCode.InvalidArgument);
            // This port can commit only local items. Refuse the whole request before reserving or spending.
            for (var i = 0; i < costs.Count; i++)
                if (costs[i].Authority != AssetAuthority.Local || costs[i].Amount <= 0)
                    return OperationResult.Rejected(ErrorCode.InvalidArgument);
            if (reward != null)
                for (var i = 0; i < reward.Items.Count; i++)
                    if (reward.Items[i].Authority != AssetAuthority.Local || reward.Items[i].Amount <= 0)
                        return OperationResult.Rejected(ErrorCode.InvalidArgument);
            if (_claims != null && _claims.HasClaimed(operationId))
                return OperationResult.Completed(operationId.Value);

            var now = _clock?.UtcNowMilliseconds ?? 0L;
            using (var batch = _save.BeginBatch(SaveBucket.HotProgress))
            {
                if (_claims != null && !_claims.TryReserveOnce(batch, operationId))
                    return OperationResult.Completed(operationId.Value);
                if (!_inventory.TrySpendBundle(batch, costs, spendOrder, source, operationId, now))
                    return OperationResult.Rejected(ErrorCode.InsufficientBalance);
                if (reward != null)
                {
                    for (var i = 0; i < reward.Items.Count; i++)
                    {
                        var item = reward.Items[i];
                        if (item.Authority == AssetAuthority.Local)
                            _inventory.Grant(batch, item.ItemId, item.Amount, item.Origin == CurrencyOrigin.Paid, source, operationId, now);
                    }
                }
                return _save.Commit(batch).ToOperationResult(operationId.Value);
            }
        }

        public OperationResult<long> ClawbackPaid(string itemId, long amount, string source, OperationId revocationId)
        {
            if (string.IsNullOrWhiteSpace(itemId) || amount <= 0 || !revocationId.IsValid)
                return OperationResult<long>.Rejected(ErrorCode.InvalidArgument);
            if (_claims != null && _claims.HasClaimed(revocationId))
                return OperationResult<long>.Completed(0, revocationId.Value);

            using (var batch = _save.BeginBatch(SaveBucket.HotProgress))
            {
                if (_claims != null && !_claims.TryReserveOnce(batch, revocationId))
                    return OperationResult<long>.Completed(0, revocationId.Value);
                var deducted = _inventory.ClawbackPaid(batch, itemId, amount, source, revocationId, _clock?.UtcNowMilliseconds ?? 0L);
                var commit = _save.Commit(batch);
                if (commit.Succeeded)
                    return OperationResult<long>.Completed(deducted, revocationId.Value);
                return commit.Status == SaveCommitStatus.Indeterminate
                    ? OperationResult<long>.PendingRecovery(ErrorCode.SaveRecoveryRequired, deducted, revocationId.Value)
                    : OperationResult<long>.Rejected(commit.Reason, revocationId.Value);
            }
        }
    }

    public sealed class EconomyFulfillmentPort : IRewardFulfillmentPort, ILocalRefundPort
    {
        private readonly DualLedgerInventoryModel _inventory;
        private readonly IClock _clock;

        public EconomyFulfillmentPort(DualLedgerInventoryModel inventory, IClock clock = null)
        {
            _inventory = inventory ?? throw new ArgumentNullException(nameof(inventory));
            _clock = clock;
        }

        public OperationResult PrepareRefund(ISaveBatch hotProgressBatch, RewardSpec localPaid, OperationId refundId)
        {
            if (!refundId.IsValid || localPaid == null || localPaid.Items.Count == 0)
                return OperationResult.Rejected(ErrorCode.InvalidArgument);
            foreach (var item in localPaid.Items)
                if (item.Authority != AssetAuthority.Local || item.Origin != CurrencyOrigin.Paid ||
                    string.IsNullOrWhiteSpace(item.ItemId) || item.Amount <= 0)
                    return OperationResult.Rejected(ErrorCode.InvalidArgument);

            var now = _clock?.UtcNowMilliseconds ?? 0L;
            foreach (var item in localPaid.Items)
                _inventory.ClawbackPaid(hotProgressBatch, item.ItemId, item.Amount, "iap_refund", refundId, now);
            return OperationResult.Completed(refundId.Value);
        }

        public OperationResult PrepareGrantLocal(ISaveBatch hotProgressBatch, RewardSpec reward, string source, OperationId operationId)
        {
            if (reward == null || reward.Items.Count == 0)
                return OperationResult.Completed(operationId.Value);

            var now = _clock?.UtcNowMilliseconds ?? 0L;
            for (var i = 0; i < reward.Items.Count; i++)
            {
                var item = reward.Items[i];
                if (item.Authority != AssetAuthority.Local) continue;
                var isPaid = item.Origin == CurrencyOrigin.Paid;
                _inventory.Grant(hotProgressBatch, item.ItemId, item.Amount, isPaid, source, operationId, now);
            }
            return OperationResult.Completed(operationId.Value);
        }
    }

    [HcgfModule(Id = "hcgf.economy", DisplayName = "HCGF Dual-Ledger Economy", Order = 60, Platforms = HcgfPlatforms.All)]
    [HcgfModuleCategory(ModuleCategory.Economy)]
    [HcgfModuleSave(DualLedgerInventoryModel.Key, 1)]
    [HcgfRequiresCapability(typeof(ISaveService))]
    [HcgfProvidesCapability(typeof(IRewardFulfillmentPort))]
    [HcgfProvidesCapability(typeof(IEconomyQueryPort))]
    [HcgfProvidesCapability(typeof(IEconomyExchangePort))]
    [HcgfProvidesCapability(typeof(IEconomyClawbackPort))]
    [HcgfProvidesCapability(typeof(DualLedgerInventoryModel))]
    [HcgfProvidesCapability(typeof(EconomyService))]
    internal sealed class EconomyModuleInstaller : IHcgfModuleInstaller
    {
        public void Install(IServiceRegistrar registrar, IModuleInstallContext context)
        {
            registrar.RegisterFactory<DualLedgerInventoryModel>(_ =>
            {
                var inv = new DualLedgerInventoryModel();
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                HcgfLiveDiagnosticsBridge.QueryEconomyLedger = inv.ReadDiagnosticsLedger;
#endif
                return inv;
            });
            registrar.RegisterFactory<ISaveableModel>(r => r.Resolve<DualLedgerInventoryModel>());
            registrar.RegisterFactory<IRewardFulfillmentPort>(r =>
            {
                var inv = r.Resolve<DualLedgerInventoryModel>();
                r.TryResolve<IClock>(out var clock);
                return new EconomyFulfillmentPort(inv, clock);
            });
            registrar.RegisterFactory<EconomyService>(r =>
            {
                var save = r.Resolve<ISaveService>();
                var inv = r.Resolve<DualLedgerInventoryModel>();
                r.TryResolve<ILocalClaimLedger>(out var claims);
                r.TryResolve<IClock>(out var clock);
                return new EconomyService(save, inv, claims, clock);
            });
            registrar.RegisterFactory<IEconomyQueryPort>(r => r.Resolve<EconomyService>());
            registrar.RegisterFactory<IEconomyExchangePort>(r => r.Resolve<EconomyService>());
            registrar.RegisterFactory<IEconomyClawbackPort>(r => r.Resolve<EconomyService>());
        }
    }
}

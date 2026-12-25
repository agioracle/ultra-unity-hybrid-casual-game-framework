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
                return commit.Succeeded
                    ? OperationResult<long>.Completed(deducted, revocationId.Value)
                    : OperationResult<long>.Rejected(commit.Reason, revocationId.Value);
            }
        }
    }

    public sealed class EconomyFulfillmentPort : IRewardFulfillmentPort
    {
        private readonly DualLedgerInventoryModel _inventory;
        private readonly IClock _clock;

        public EconomyFulfillmentPort(DualLedgerInventoryModel inventory, IClock clock = null)
        {
            _inventory = inventory ?? throw new ArgumentNullException(nameof(inventory));
            _clock = clock;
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
                HcgfLiveDiagnosticsBridge.QueryEconomyLedger = () =>
                {
                    var rows = new List<string>(inv.LedgerCount);
                    for (var i = 0; i < inv.LedgerCount; i++)
                    {
                        var tx = inv.GetLedgerEntry(i);
                        rows.Add($"[{tx.TimestampUtcMs}] {tx.ItemId} free={tx.DeltaFree:+#;-#;0} paid={tx.DeltaPaid:+#;-#;0} src={tx.Source} op={tx.OperationId}");
                    }
                    return rows;
                };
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

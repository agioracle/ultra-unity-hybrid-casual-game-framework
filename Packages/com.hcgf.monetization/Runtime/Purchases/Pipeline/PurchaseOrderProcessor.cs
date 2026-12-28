using System;
using System.Collections.Generic;
using System.Threading;
using HCGF.Contracts.Economy;
using Cysharp.Threading.Tasks;
using HCGF.Contracts.Analytics;
using HCGF.Contracts.Lifecycle;
using HCGF.Contracts.Monetization;
using HCGF.Contracts.Save;
using HCGF.Kernel.Identity;
using HCGF.Kernel.Results;
using HCGF.Monetization.Core.Entitlements;
using HCGF.Monetization.Core.Fencing;
using HCGF.Monetization.Core.Fulfillment;
using HCGF.Monetization.Core.Revenue;
using HCGF.Monetization.Purchases.Ledger;
using HCGF.Monetization.Purchases.Gateways;

namespace HCGF.Monetization.Purchases.Pipeline
{
    /// <summary>
    /// Focused post-checkout order verification, fulfillment, confirm-only acknowledgement, and attribution processor:
    ///   StorePending -> Verified -> Fulfilled -> Confirmed -> Completed
    /// Enforces confirm-only retries: once Verified &amp; Fulfilled are persisted, retries NEVER re-verify or re-grant.
    /// </summary>
    public sealed class PurchaseOrderProcessor
    {
        private readonly IPurchaseChannel _channel;
        private readonly IPurchaseVerificationGateway _gateway;
        private readonly ISaveService _save;
        private readonly PendingOrderLedgerModel _orders;
        private readonly EntitlementService _entitlements;
        private readonly MonetizationFulfillmentService _fulfillment;
        private readonly MonetizationTransactionGuard _guard;
        private readonly RevenueAttributionBridge _revenueBridge;
        private readonly IOperationTracer _tracer;
        private readonly IProductCatalog _catalog;

        public PurchaseOrderProcessor(
            IPurchaseChannel channel,
            IPurchaseVerificationGateway gateway,
            ISaveService save,
            PendingOrderLedgerModel orders,
            EntitlementService entitlements,
            MonetizationFulfillmentService fulfillment,
            MonetizationTransactionGuard guard = null,
            RevenueAttributionBridge revenueBridge = null,
            IOperationTracer tracer = null,
            IProductCatalog catalog = null)
        {
            _channel = channel ?? throw new ArgumentNullException(nameof(channel));
            _gateway = gateway ?? throw new ArgumentNullException(nameof(gateway));
            _save = save ?? throw new ArgumentNullException(nameof(save));
            _orders = orders ?? throw new ArgumentNullException(nameof(orders));
            _entitlements = entitlements ?? throw new ArgumentNullException(nameof(entitlements));
            _fulfillment = fulfillment ?? throw new ArgumentNullException(nameof(fulfillment));
            _guard = guard ?? new MonetizationTransactionGuard();
            _revenueBridge = revenueBridge;
            _tracer = tracer;
            _catalog = catalog;
        }

        public async UniTask<OperationResult> ProcessAsync(PendingPurchaseOrder order, PlayerSessionSnapshot ownerSnapshot, CancellationToken txCt,
            IPlayerSession session = null)
        {
            bool Current() => order.OwnerStorageId == ownerSnapshot.Scope.StorageId &&
                (session == null || session.IsCurrent(ownerSnapshot)) && _guard.IsOwnerStillCurrent(in ownerSnapshot);
            OperationResult Changed() => OperationResult.PendingRecovery(ErrorCode.OwnerChanged, order.OrderId);
            if (!Current()) return Changed();
            // Do not mutate the ledger's live instance before the save batch captures it.
            order = order.Copy();
            var opId = OperationId.Compose("iap", order.OrderId);

            // Confirm-only retry barrier: if already verified & fulfilled, skip directly to store acknowledge!
            if (!order.Verified && order.State < PurchaseOrderState.Fulfilled)
            {
                var verifyRes = order.ProtocolFamily == PurchaseProtocolFamily.OrderPrecreatePushPoll
                    ? _gateway is IBoundOrderPoll bound
                        ? await bound.PollOrderStatusAsync(order.OwnerStorageId, order.OrderId, order.ProductId, order.StoreId, txCt)
                        : await _gateway.PollOrderStatusAsync(order.OwnerStorageId, order.OrderId, txCt)
                    : await _gateway.VerifyReceiptAsync(order.OwnerStorageId, order.OrderId, order.ProductId, order.StoreId, order.StoreToken, txCt);

                if (!verifyRes.Succeeded)
                {
                    if (verifyRes.Status == OperationStatus.Rejected && Current())
                    {
                        var receiptTag = verifyRes.Receipt;
                        var terminal = order.Copy();
                        terminal.State = string.Equals(receiptTag, "order_refunded", StringComparison.OrdinalIgnoreCase)
                            ? PurchaseOrderState.Refunded
                            : PurchaseOrderState.Cancelled;
                        terminal.Acknowledged = true;
                        var rejectedCommit = PersistOrder(terminal);
                        if (!rejectedCommit.Succeeded) return OperationResult.PendingRecovery(rejectedCommit.ToOperationResult().Reason, order.OrderId);
                        _tracer?.Record(opId, "order_terminated", verifyRes.Reason.ToString());
                    }
                    return verifyRes.WithoutValue();
                }

                if (!Current())
                    return OperationResult.PendingRecovery(ErrorCode.OwnerChanged, order.OrderId);

                var grant = verifyRes.Value;
                if (grant.IsPendingServerPush)
                    return OperationResult.PendingRecovery(ErrorCode.NotReady, order.OrderId);

                order.State = PurchaseOrderState.Verified;
                if (grant.PriceUsd > 0)
                {
                    order.PriceUsd = grant.PriceUsd;
                    order.CurrencyCode = string.IsNullOrEmpty(grant.CurrencyCode) ? "USD" : grant.CurrencyCode;
                }
                else if (_catalog != null)
                {
                    var display = _catalog.GetDisplayInfo(order.ProductId);
                    order.PriceUsd = display.PriceAmount;
                    order.CurrencyCode = string.IsNullOrEmpty(display.CurrencyCode) ? "USD" : display.CurrencyCode;
                }
                else
                {
                    order.PriceUsd = grant.PriceUsd;
                    order.CurrencyCode = string.IsNullOrEmpty(grant.CurrencyCode) ? "USD" : grant.CurrencyCode;
                }
                _tracer?.Record(opId, "verified", order.ProductId);

                if (!Current()) return Changed();
                if (!string.IsNullOrWhiteSpace(grant.EntitlementId))
                {
                    var entRes = _entitlements.Grant(grant.EntitlementId);
                    if (!entRes.Succeeded) return entRes;
                    // Entitlement notifications may synchronously sign into another account.
                    if (!Current()) return Changed();
                }

                // PAID means the order transaction has settled every authoritative item.
                // Keep the full verification receipt, but only stage its device-owned portion.
                var local = new List<ItemAmount>();
                if (grant.Rewards != null)
                    foreach (var item in grant.Rewards.Items)
                        if (item.Authority == AssetAuthority.Local) local.Add(item);
                if (local.Count > 0)
                {
                    var fulfillRes = await _fulfillment.FulfillRewardAsync(opId, "iap:" + order.ProductId, new RewardSpec(local), txCt);
                    if (!fulfillRes.Succeeded) return fulfillRes;
                    if (!Current())
                        return OperationResult.PendingRecovery(ErrorCode.OwnerChanged, order.OrderId);
                }

                // Persist Fulfilled & Verified BEFORE AcknowledgeOrConsumeAsync so retries stay confirm-only
                order.Verified = true;
                order.State = PurchaseOrderState.Fulfilled;
                var fulfilledCommit = PersistOrder(order);
                if (!fulfilledCommit.Succeeded) return fulfilledCommit.ToOperationResult(order.OrderId);
                _tracer?.Record(opId, "fulfilled", order.ProductId);
            }

            if (!Current()) return Changed();
            if (!string.IsNullOrEmpty(order.StoreToken))
            {
                var ack = await _channel.AcknowledgeOrConsumeAsync(order.StoreToken, txCt);
                if (!ack.Succeeded) return ack;
                if (!Current())
                    return OperationResult.PendingRecovery(ErrorCode.OwnerChanged, order.OrderId);
            }

            _tracer?.Record(opId, "confirmed", order.OrderId);

            // The ledger may own this instance. Keep its retry state until the batch commits.
            if (!Current()) return Changed();
            var completed = order.Copy();
            completed.Acknowledged = true;
            completed.State = PurchaseOrderState.Completed;
            var finalCommit = PersistOrder(completed);
            if (!finalCommit.Succeeded) return OperationResult.PendingRecovery(finalCommit.ToOperationResult().Reason, order.OrderId);

            if (!Current()) return Changed();
            _revenueBridge?.ReportPurchaseRevenue(order.ProductId, order.PriceUsd, order.CurrencyCode ?? "USD", order.OrderId);
            _tracer?.Record(opId, "order_completed", order.ProductId);
            return OperationResult.Completed(order.OrderId);
        }

        public SaveCommitResult PersistOrder(PendingPurchaseOrder order)
        {
            using var batch = _save.BeginBatch(SaveBucket.CommercialLedger);
            _orders.Upsert(batch, order);
            return _save.Commit(batch);
        }
    }
}

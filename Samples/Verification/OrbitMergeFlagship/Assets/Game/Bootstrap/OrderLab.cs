using System;
using System.Buffers;
using HCGF.Contracts.Save;
using System.Threading;
using Cysharp.Threading.Tasks;
using Game.Features.OrbitMerge;
using HCGF.Contracts.Monetization;
using HCGF.Economy;
using HCGF.Contracts.Economy;
using HCGF.Contracts.Network;
using HCGF.Kernel.Identity;
using HCGF.Kernel.Serialization;
using HCGF.Monetization.Core.Fulfillment;
using HCGF.Kernel.Results;
using HCGF.Monetization.Core.Entitlements;
using HCGF.Monetization.Purchases.Catalog;
using HCGF.Monetization.Purchases.Gateways;
using HCGF.Monetization.Purchases.Ledger;
using HCGF.Monetization.Purchases.Services;
using HCGF.Monetization.Purchases.Pipeline;
using HCGF.Contracts.Lifecycle;
using HCGF.Runtime.Lifecycle;
using HCGF.Runtime.Save;

namespace Game.Bootstrap
{
    internal sealed class OrderLab : IOrderLab
    {
        private readonly Func<Run> _factory;
        private Run _run;
        public bool HasActiveRun => _run != null;
        private readonly Func<bool, CancellationToken, UniTask<string>> _resume;
        private bool _resuming;
        public OrderLab(Func<Run> factory, Func<bool, CancellationToken, UniTask<string>> resume = null)
        {
            _factory = factory;
            _resume = resume;
        }
        public string Stats => _run?.Stats ?? "Local BFF required";

        private string _bootMessage;
        public async UniTask RecoverOnBootAsync(CancellationToken ct)
        {
            if (_resume == null || _resuming || ct.IsCancellationRequested) return;
            _resuming = true;
            try
            {
                var state = await _resume(true, ct);
                if (!ct.IsCancellationRequested && state != null) _bootMessage = "Auto: " + state;
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { }
            catch (Exception ex)
            {
                _bootMessage = "Auto: retry required";
                UnityEngine.Debug.LogWarning("[OrderLab] Recovery failed: " + ex.GetType().Name);
            }
            finally { _resuming = false; }
        }

        public string Open()
        {
            Dispose();
            if (_factory == null) return "Set a development BFF port first";
            _run = _factory();
            if (_resuming) return "Recovery in progress. Reopen to check.";
            var message = _bootMessage;
            _bootMessage = null;
            return message ?? "Test store. Tap Catalog then Bundle.";
        }

        public async UniTask<string> TapAsync(int index, CancellationToken ct)
        {
            var run = _run;
            if (run == null || index == 15) return Open();
            if (_resuming) return "Recovery in progress. Reopen to check.";
            if (run.Busy) return "Checking order...";
            run.Busy = true;
            try
            {
                if (index == 18)
                {
                    _resuming = true;
                    try
                    {
                        var state = await _resume(false, ct);
                        return run == _run ? state : null;
                    }
                    finally { _resuming = false; }
                }
                var result = await run.ExecuteAsync(index, ct);
                return run == _run ? result : null;
            }
            finally { run.Busy = false; }
        }

        public void Dispose()
        {
            _run?.Dispose();
            _run = null;
        }

        // Single, immutable development offer. Never reinterpret v1 after a catalog change.
        internal sealed class GrantIntent : ISaveableModel
        {
            public string SaveKey => "lab.resume";
            public int SchemaVersion => 1;
            public SaveBucket Bucket => SaveBucket.ColdArchive;
            public OperationId Id { get; private set; }
            private long _stars, _gems;
            public const string Source = "rewarded_ad:resume_v1";
            public RewardSpec Reward => new RewardSpec(new ItemAmount("stars", _stars),
                new ItemAmount("vip_gems", _gems, AssetAuthority.Authoritative, CurrencyOrigin.Free));

            public void Freeze(ISaveBatch batch, OperationId id)
            {
                batch.MarkDirty(this);
                Id = id;
                _stars = 4;
                _gems = 7;
            }

            public void ResetToDefault() { Id = default; _stars = _gems = 0; }

            public void Serialize(IBufferWriter<byte> writer)
            {
                SaveBinaryIO.WriteString(writer, Id.Value ?? "");
                SaveBinaryIO.WriteInt64(writer, _stars);
                SaveBinaryIO.WriteInt64(writer, _gems);
            }

            public void Deserialize(ReadOnlySpan<byte> data, int schemaVersion)
            {
                var offset = 0;
                if (schemaVersion != 1 || !SaveBinaryIO.TryReadString(data, ref offset, out var value) ||
                    !SaveBinaryIO.TryReadInt64(data, ref offset, out var stars) ||
                    !SaveBinaryIO.TryReadInt64(data, ref offset, out var gems) || offset != data.Length)
                    throw new InvalidOperationException("Unreadable grant intent");
                if (value == "" && stars == 0 && gems == 0) { ResetToDefault(); return; }
                if (!OperationId.TryParse(value, out var id) || stars != 4 || gems != 7)
                    throw new InvalidOperationException("Invalid grant intent");
                Id = id;
                _stars = stars;
                _gems = gems;
            }
        }

        // Synthetic receipts for the local dev verifier only. Never opens a platform checkout.
        internal sealed class TestStore : IPurchaseChannel
        {
            public string StoreId => "apple";
            public PurchaseProtocolFamily ProtocolFamily => PurchaseProtocolFamily.ReceiptPull;
            public StorePaymentCapability PaymentCapability => StorePaymentCapability.DirectIap;
            public CapabilityReadiness CheckReadiness(string operation = null) => CapabilityReadiness.Ready();
            public string Token, ClientId, Product;
            public bool Alias, Cancel, DropAck, FullOnAck;
            public InMemoryBucketStore LabStorage;
            public int Acks;

            public UniTask<OperationResult<string>> ExecuteStoreCheckoutAsync(string productId, string storeSku,
                string serverOrderIdOrNonce, CancellationToken ct = default)
            {
                if (Cancel || ct.IsCancellationRequested) return UniTask.FromResult(OperationResult<string>.Cancelled());
                if (!Alias)
                {
                    Token = "sample-only-" + Guid.NewGuid().ToString("N");
                    ClientId = serverOrderIdOrNonce;
                    Product = productId;
                }
                return UniTask.FromResult(OperationResult<string>.Completed(Token));
            }

            public UniTask<OperationResult> AcknowledgeOrConsumeAsync(string storeTransactionToken, CancellationToken ct = default)
            {
                Acks++;
                if (FullOnAck) LabStorage.NextWriteOutcome = BucketWriteOutcome.CapacityExceeded;
                if (!DropAck) return UniTask.FromResult(OperationResult.Completed());
                DropAck = false;
                return UniTask.FromResult(OperationResult.PendingRecovery(new ErrorCode("lab_ack_lost")));
            }
        }

        internal sealed class RefundObserver : IEntitlementRevocationHandler
        {
            public int Count { get; private set; }
            public UniTask HandleRevocationAsync(EntitlementRevocationContext context, CancellationToken ct = default)
            {
                Count++;
                return UniTask.CompletedTask;
            }
        }

        internal sealed class Run : IDisposable
        {
            private readonly PlayerSessionService _owner;
            private readonly HttpPurchaseVerificationGateway _gateway;
            private readonly ProductCatalog _catalog;
            private readonly TestStore _store;
            private readonly DualLedgerInventoryModel _items;
            private readonly PendingOrderLedgerModel _orders;
            private readonly ShardedSaveService _save;
            private readonly PurchaseService _purchases;
            private readonly EntitlementService _rights;
            private readonly MonetizationFulfillmentService _fulfillment;
            private readonly IBffHttpClient _client;
            private readonly BffRevocationSyncService _sync;
            private readonly RefundObserver _refunds;
            private readonly LocalClaimLedgerModel _claims;
            private readonly PendingFulfillmentLedgerModel _pending;
            private readonly OperationId _mixed = OperationId.Compose("mixed", Guid.NewGuid().ToString("N"));
            private bool _interrupt = true;
            private sealed class InterruptedWrite : Exception { }
            private string _wx, _tt;
            private readonly PurchaseOrderProcessor _processor;
            private string _lastPushId;
            public bool Busy;
            public string Stats => $"Coins {_items.GetBalance("coins").Paid}   Gems {_items.GetBalance("gems").Paid}   Pending {_orders.GetPendingOrders().Count}   Ack {_store.Acks}";

            public Run(PlayerSessionService owner, HttpPurchaseVerificationGateway gateway, ProductCatalog catalog,
                TestStore store, DualLedgerInventoryModel items, PendingOrderLedgerModel orders, ShardedSaveService save,
                PurchaseService purchases, PurchaseOrderProcessor processor, EntitlementService rights, MonetizationFulfillmentService fulfillment,
                IBffHttpClient client, BffRevocationSyncService sync, RefundObserver refunds,
                LocalClaimLedgerModel claims, PendingFulfillmentLedgerModel pending)
            {
                _owner = owner;
                _gateway = gateway;
                _catalog = catalog;
                _store = store;
                _items = items;
                _orders = orders;
                _save = save;
                _purchases = purchases;
                _processor = processor;
                _rights = rights;
                _fulfillment = fulfillment;
                _client = client;
                _sync = sync;
                _refunds = refunds;
                _claims = claims;
                _pending = pending;
            }

            internal async UniTask<string> ResumeAsync(GrantIntent intent, OperationId expected, bool boot, CancellationToken ct)
            {
                var scope = _owner.Current.Scope.StorageId;
                if (!_save.IsLoaded || _save.RecoveryRequired) return "Storage unavailable";
                var first = !intent.Id.IsValid;
                if (first && boot) return null;
                if (first)
                {
                    using var batch = _save.BeginBatch(intent.Bucket);
                    intent.Freeze(batch, expected);
                    if (!_save.Commit(batch).Succeeded) return "Intent not saved. Retry";
                }
                if (intent.Id != expected) return "Wrong grant owner";
                foreach (var entry in _pending.Entries)
                {
                    if (entry.OperationId != expected.Value || !entry.Applied) continue;
                    // A completed commercial entry alone cannot prove a local credit.
                    if (!_claims.HasClaimed(expected) || _items.GetBalance("stars").Free != 4)
                        return "Ledger mismatch. Inspect save";
                    if (boot) return "Already applied   Stars 4";
                    break;
                }
                ct.ThrowIfCancellationRequested();
                // Stop before StageLocalRewards on the first tap. A fresh graph on the next
                // tap must be able to reconstruct both halves without the old session.
                var prior = _items.GetBalance("stars").Free;
                var result = first
                    ? await _fulfillment.FulfillAuthoritativeIfNeededAsync(intent.Id, GrantIntent.Source, intent.Reward, ct)
                    : await _fulfillment.FulfillRewardAsync(intent.Id, GrantIntent.Source, intent.Reward, ct);
                if (!result.Succeeded) return $"Saved. Retry {result.Reason}";
                _save.LoadForCurrentSession();
                if (_save.RecoveryRequired || intent.Id != expected) return "Storage unavailable";
                var remote = await ReadWalletAsync(scope, "vip_gems", ct);
                if (!remote.HasValue) return "Wallet unavailable. Retry";
                var stars = _items.GetBalance("stars").Free;
                if (remote.Value != 7 || stars != (first ? 0 : 4)) return $"Mismatch   Remote {remote}   Stars {stars}";
                var status = first ? "Restart now" : prior == 0 ? "Recovered" : "Replay";
                return $"{status}   Remote {remote}   Stars {stars}";
            }

            private async UniTask<long?> ReadWalletAsync(string scope, string item, CancellationToken ct)
            {
                var owner = _owner.Current;
                if (!owner.IsReady || owner.Scope.StorageId != scope) return null;
                var response = await _client.GetAuthenticatedAsync(scope, "/v1/wallet/" + item, ct: ct);
                if (!response.IsSuccess || !_owner.IsCurrent(owner)) return null;
                var row = MiniJsonReader.ParseObject(response.Body);
                if (row.GetString("scopeId") != scope || row.GetString("itemId") != item ||
                    !row.TryGetInt64("balance", out var amount) || amount < 0) return null;
                return amount;
            }

            private async UniTask<string> MixedAsync(string scope, CancellationToken ct)
            {
                // Only the local test BFF accepts this development grant without platform proof.
                var spec = new RewardSpec(new ItemAmount("stars", 4),
                    new ItemAmount("vip_gems", 7, AssetAuthority.Authoritative, CurrencyOrigin.Free));
                string status;
                try
                {
                    var result = await _fulfillment.FulfillRewardAsync(_mixed, "rewarded_ad:bonus", spec, ct,
                        onHotProgressBatch: _ =>
                        {
                            if (!_interrupt) return;
                            _interrupt = false;
                            throw new InterruptedWrite();
                        });
                    if (!result.Succeeded) return $"Mixed {result.Status} {result.Reason}";
                    status = "Applied";
                }
                catch (InterruptedWrite) { status = "Interrupted"; }
                _save.LoadForCurrentSession();
                var remote = await ReadWalletAsync(scope, "vip_gems", ct);
                if (!remote.HasValue) return $"{status}   Wallet unavailable";
                return $"{status}   Remote {remote}   Stars {_items.GetBalance("stars").Free}";
            }

            // This diagnostic bypasses checkout to test idempotency keys. Keep its
            // server orders in the same ledger as regular checkout for recovery.
            private bool RememberPush(PlayerSessionSnapshot owner, string id, string sku, string store)
            {
                if (!_owner.IsCurrent(owner) || string.IsNullOrWhiteSpace(id)) return false;
                var scope = owner.Scope.StorageId;
                var prior = _orders.Find(id);
                if (prior != null)
                {
                    if (prior.OwnerStorageId != scope || prior.ProductId != sku || prior.StoreId != store ||
                        prior.ProtocolFamily != PurchaseProtocolFamily.OrderPrecreatePushPoll) return false;
                }
                else if (!_processor.PersistOrder(new PendingPurchaseOrder
                {
                    OwnerStorageId = scope, OrderId = id, ProductId = sku, StoreId = store,
                    ProtocolFamily = PurchaseProtocolFamily.OrderPrecreatePushPoll,
                    State = PurchaseOrderState.StorePending
                }).Succeeded) return false;
                _lastPushId = id;
                return true;
            }

            public async UniTask<string> ExecuteAsync(int i, CancellationToken ct)
            {
                var owner = _owner.Current;
                var scope = owner.Scope.StorageId;
                if (i == 19)
                {
                    // Same owner, two independent checkout intents. Never invoke a store or send a webhook.
                    const string sku = "no_ads_pack", storeId = "wechat_midas";
                    var key = scope + "-reserve-wx";
                    var first = await _gateway.PrecreateOrderAsync(scope, sku, storeId, key, ct);
                    if (!first.Succeeded) return "Reserve: " + first.Reason;
                    if (!RememberPush(owner, first.Value, sku, storeId)) return "Reserve not saved. Retry";
                    var retry = await _gateway.PrecreateOrderAsync(scope, sku, storeId, key, ct);
                    if (!retry.Succeeded || first.Value != retry.Value) return "Retry mismatch. Check BFF";
                    var other = await _gateway.PrecreateOrderAsync(scope, sku, "douyin_pay", scope + "-reserve-tt", ct);
                    if (other.Succeeded) return "Duplicate accepted. Check BFF";
                    if (other.Reason.ToString() != "order_pending") return "Second: " + other.Reason;
                    return "WX retry same. TT blocked: order_pending";
                }
                if (i == 17)
                {
                    var coins = await ReadWalletAsync(scope, "coins", ct);
                    if (!coins.HasValue) return "Wallet unavailable";
                    var gems = await ReadWalletAsync(scope, "gems", ct);
                    if (!gems.HasValue) return "Wallet unavailable";
                    var match = coins.Value == _items.GetBalance("coins").Paid && gems.Value == _items.GetBalance("gems").Paid;
                    return $"Server {coins}/{gems}   " + (match ? "Match" : "Mismatch");
                }
                if (i == 16)
                {
                    var result = await _sync.SyncServerRevocationsAsync(ct);
                    if (!result.Succeeded) return $"Refunds {result.Status} {result.Reason}";
                    return $"Rows {result.Value}   Handled {_refunds.Count}   Bundle {_rights.HasEntitlement("starter_pack")}";
                }
                if (i == 0)
                {
                    var sync = await _catalog.SyncFromSourcesAsync(ct);
                    return sync.Succeeded ? $"Catalog {_catalog.AllProducts.Count}   {_catalog.ResolveStoreSku("starter_pack", "apple")}" : $"Catalog {sync.Status} {sync.Reason}";
                }
                if (i == 6) _save.LoadForCurrentSession();
                if (i == 7) return await MixedAsync(scope, ct);
                if (i == 6)
                {
                    var state = _orders.Orders.Count == 0 ? "None" : _orders.Orders[_orders.Orders.Count - 1].State.ToString();
                    return $"Last {state}   Bundle {_rights.HasEntitlement("starter_pack")}";
                }
                if (i == 5) return "Recover " + (await _purchases.RecoverPendingAsync(ct)).Status;
                if (i == 12 || i == 13)
                {
                    var store = i == 12 ? "wechat_midas" : "douyin_pay";
                    var previous = i == 12 ? _wx : _tt;
                    var created = await _gateway.PrecreateOrderAsync(scope, "gems_500", store, scope + "-" + store, ct);
                    if (!created.Succeeded) return store + " " + created.Status;
                    if (!RememberPush(owner, created.Value, "gems_500", store)) return "Order not saved. Retry";
                    if (i == 12) _wx = created.Value;
                    else _tt = created.Value;
                    return store + (previous == null ? " created" : previous == created.Value ? " same order" : " ID changed");
                }
                if (i == 14)
                {
                    if (_lastPushId == null) return "Tap WX or TT first";
                    var recovery = await _purchases.RecoverPendingAsync(ct);
                    if (!recovery.Succeeded) return "Poll " + recovery.Status + " " + recovery.Reason;
                    var order = _orders.Find(_lastPushId);
                    if (order == null || !_owner.IsCurrent(owner)) return "Order unavailable";
                    return order.State == PurchaseOrderState.StorePending
                        ? "Waiting for push. No grant." : "Poll " + order.State;
                }
                if (_catalog.AllProducts.Count == 0) return "Tap Catalog first";
                if ((i == 2 || i == 3 || i >= 8 && i <= 10) && _store.Token == null) return "Tap Bundle first";
                if (i == 2 || i >= 8 && i <= 10)
                {
                    var sku = i == 9 ? (_store.Product == "starter_pack" ? "gems_500" : "starter_pack") : _store.Product;
                    var replay = await _gateway.VerifyReceiptAsync(i == 8 ? scope + "_other" : scope,
                        _store.ClientId, sku, _store.StoreId, i == 10 ? "" : _store.Token, ct);
                    return $"Verify {replay.Status} {replay.Reason}";
                }
                _store.Alias = i == 3;
                _store.DropAck = i == 4;
                _store.FullOnAck = i == 20 && _store.LabStorage != null;
                _store.Cancel = i == 11;
                try
                {
                    var purchase = await _purchases.PurchaseAsync(i == 1 ? "starter_pack" : i == 3 ? _store.Product : "gems_500", ct);
                    return $"Checkout {purchase.Status} {purchase.Reason}";
                }
                finally
                {
                    if (_store.FullOnAck) _store.LabStorage.NextWriteOutcome = BucketWriteOutcome.Succeeded;
                    _store.Alias = _store.DropAck = _store.Cancel = _store.FullOnAck = false;
                }
            }

            public void Dispose() => _owner.Dispose();
        }
    }
}

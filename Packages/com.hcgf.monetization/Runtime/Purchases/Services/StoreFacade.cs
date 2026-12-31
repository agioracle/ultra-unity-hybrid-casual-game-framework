using System;
using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using HCGF.Contracts.Monetization;
using HCGF.Kernel.Results;
using HCGF.Runtime.Lifecycle;

namespace HCGF.Monetization.Purchases.Services
{
    /// <summary>
    /// L0 business-facing store facade unifying IPurchaseService, IProductCatalog, and IEntitlementQuery
    /// behind one intuitive contract without relaxing any dual-protocol or confirm-only guarantees.
    /// Isolates purchase &amp; recovery execution onto TransactionScope so closing UI never aborts an active order.
    /// </summary>
    public sealed class StoreFacade : IStore
    {
        private readonly IPurchaseService _purchases;
        private readonly IProductCatalog _catalog;
        private readonly IEntitlementQuery _entitlements;
        private readonly LifecycleScopeRegistry _scopes;

        public bool CanPurchase => _purchases.CheckReadiness("purchase").IsReady;
        public StorePaymentCapability PaymentCapability => _purchases.PaymentCapability;
        public IReadOnlyCollection<ProductDefinition> AllProducts => _catalog.AllProducts;
        public IPurchaseService Advanced => _purchases;

        public event Action<string, bool> EntitlementChanged
        {
            add { if (_entitlements != null) _entitlements.EntitlementChanged += value; }
            remove { if (_entitlements != null) _entitlements.EntitlementChanged -= value; }
        }

        public StoreFacade(
            IPurchaseService purchases,
            IProductCatalog catalog,
            IEntitlementQuery entitlements = null,
            LifecycleScopeRegistry scopes = null)
        {
            _purchases = purchases ?? throw new ArgumentNullException(nameof(purchases));
            _catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
            _entitlements = entitlements;
            _scopes = scopes;
        }

        public ProductDisplayInfo GetProduct(string productId) => _catalog.GetDisplayInfo(productId);

        public bool HasEntitlement(string entitlementId)
            => _entitlements != null && _entitlements.HasEntitlement(entitlementId);

        public UniTask<OperationResult> PurchaseAsync(string productId, CancellationToken ct = default)
        {
            ct.ThrowIfCancellationRequested();
            if (_scopes == null)
                return _purchases.PurchaseAsync(productId, ct);
            return ExecuteIsolatedAsync(txCt => _purchases.PurchaseAsync(productId, txCt), _scopes.TransactionScope.Token, ct);
        }

        public UniTask<OperationResult> RestoreAsync(CancellationToken ct = default)
        {
            ct.ThrowIfCancellationRequested();
            if (_scopes == null)
                return _purchases.RecoverPendingAsync(ct);
            return ExecuteIsolatedAsync(txCt => _purchases.RecoverPendingAsync(txCt), _scopes.TransactionScope.Token, ct);
        }

        private static async UniTask<OperationResult> ExecuteIsolatedAsync(
            Func<CancellationToken, UniTask<OperationResult>> work,
            CancellationToken transactionCt,
            CancellationToken callerCt)
        {
            if (!callerCt.CanBeCanceled)
                return await work(transactionCt);

            var completion = new UniTaskCompletionSource<OperationResult>();
            RunTransactionToCompletionAsync(work, transactionCt, completion).Forget();
            using (callerCt.Register(() => completion.TrySetCanceled(callerCt)))
            {
                return await completion.Task;
            }
        }

        private static async UniTaskVoid RunTransactionToCompletionAsync(
            Func<CancellationToken, UniTask<OperationResult>> work,
            CancellationToken transactionCt,
            UniTaskCompletionSource<OperationResult> completion)
        {
            try
            {
                var res = await work(transactionCt);
                completion.TrySetResult(res);
            }
            catch (OperationCanceledException ex)
            {
                completion.TrySetCanceled(ex.CancellationToken);
            }
            catch (Exception ex)
            {
                completion.TrySetException(ex);
            }
        }
    }
}

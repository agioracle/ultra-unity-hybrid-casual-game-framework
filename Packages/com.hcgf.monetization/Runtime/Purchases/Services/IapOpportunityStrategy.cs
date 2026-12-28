using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using HCGF.Contracts.Monetization;
using HCGF.Kernel.Identity;
using HCGF.Kernel.Results;

namespace HCGF.Monetization.Purchases.Services
{
    /// <summary>
    /// Monetization opportunity execution strategy for OfferOptionKind.IapProduct.
    /// Registered by PurchasesModule so Opportunities stays 0-coupled to concrete Purchases implementations.
    /// </summary>
    public sealed class IapOpportunityStrategy : IOpportunityExecutionStrategy
    {
        private readonly IPurchaseService _purchases;

        public OfferOptionKind SupportedKind => OfferOptionKind.IapProduct;

        public IapOpportunityStrategy(IPurchaseService purchases)
            => _purchases = purchases ?? throw new ArgumentNullException(nameof(purchases));

        public UniTask<OperationResult> ExecuteAsync(OpportunityOption option, OperationId operationId, CancellationToken ct = default)
        {
            if (ct.IsCancellationRequested) return UniTask.FromResult(OperationResult.Cancelled());
            if (option == null) return UniTask.FromResult(OperationResult.Rejected(ErrorCode.InvalidArgument));
            return _purchases.PurchaseAsync(option.PlacementOrProductId, ct);
        }
    }
}

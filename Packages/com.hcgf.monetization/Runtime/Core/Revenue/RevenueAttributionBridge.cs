using System;
using System.Collections.Generic;
using HCGF.Contracts.Analytics;
using HCGF.Contracts.Monetization;
using HCGF.Contracts.Privacy;
using HCGF.Runtime.Lifecycle;

namespace HCGF.Monetization.Core.Revenue
{
    /// <summary>
    /// Single fail-closed, consent-gated revenue attribution bridge shared by Ads (ILRD) and Purchases (IAP).
    /// Zero attribution calls are dispatched unless IConsentService.AllowsThirdPartySdks is true.
    /// </summary>
    public sealed class RevenueAttributionBridge
    {
        private readonly IConsentService _consent;
        private readonly IReadOnlyList<IAttributionProvider> _providers;

        public RevenueAttributionBridge(
            IConsentService consent = null,
            IEnumerable<IAttributionProvider> providers = null)
        {
            _consent = consent;
            _providers = providers == null
                ? Array.Empty<IAttributionProvider>()
                : new List<IAttributionProvider>(providers);
        }

        public bool AllowsReporting => _consent != null && _consent.AllowsThirdPartySdks;

        public void ReportAdRevenue(in AdRevenueInfo info)
        {
            if (!AllowsReporting || _providers.Count == 0) return;
            var copy = info;
            MultiProviderFanout.InvokeEach(_providers, p =>
            {
                if (AllowsReporting) p.ReportAdRevenue(in copy);
            });
        }

        public void ReportPurchaseRevenue(string productId, double priceUsd, string currencyCode, string orderId)
        {
            if (!AllowsReporting || _providers.Count == 0) return;
            var cur = string.IsNullOrEmpty(currencyCode) ? "USD" : currencyCode;
            MultiProviderFanout.InvokeEach(_providers, p =>
            {
                if (AllowsReporting) p.ReportPurchaseRevenue(productId, priceUsd, cur, orderId);
            });
        }
    }
}

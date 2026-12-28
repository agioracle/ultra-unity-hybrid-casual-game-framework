using System;
using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using HCGF.Contracts.Analytics;
using HCGF.Contracts.Config;
using HCGF.Contracts.Lifecycle;
using HCGF.Contracts.Monetization;
using HCGF.Contracts.Save;
using HCGF.Kernel.Identity;
using HCGF.Kernel.Results;
using HCGF.Monetization.Ads.Ledger;
using HCGF.Monetization.Ads.Policy;
using HCGF.Monetization.Ads.Presentation;
using HCGF.Monetization.Core.Fulfillment;

namespace HCGF.Monetization.Ads.Formats
{
    /// <summary>
    /// Focused rewarded ad coordinator enforcing:
    /// 1. Multi-item FrozenRewardQuote persistence in CommercialLedger BEFORE ad dispatch.
    /// 2. Guarded presentation detached from caller UI CancellationToken with audio interrupt &amp; owner fencing.
    /// 3. Honest Unconfirmed state when interrupted without provider completion.
    /// 4. Crash-safe two-phase idempotent fulfillment via MonetizationFulfillmentService.
    /// </summary>
    public sealed class RewardedAdService : IRewardedAdService
    {
        private readonly AdPresentationCoordinator _presentation;
        private readonly ISaveService _save;
        private readonly ILocalClaimLedger _claims;
        private readonly FrozenQuoteLedgerModel _quoteLedger;
        private readonly MonetizationFulfillmentService _fulfillment;
        private readonly AdFrequencyTracker _frequency;
        private readonly AdPolicySettings _settings;
        private readonly IRemoteConfigService _remoteConfig;
        private readonly IOperationTracer _tracer;

        public RewardedAdService(
            AdPresentationCoordinator presentation,
            ISaveService save,
            ILocalClaimLedger claims,
            FrozenQuoteLedgerModel quoteLedger,
            MonetizationFulfillmentService fulfillment,
            AdFrequencyTracker frequency,
            AdPolicySettings settings = null,
            IRemoteConfigService remoteConfig = null,
            IOperationTracer tracer = null)
        {
            _presentation = presentation ?? throw new ArgumentNullException(nameof(presentation));
            _save = save ?? throw new ArgumentNullException(nameof(save));
            _claims = claims ?? throw new ArgumentNullException(nameof(claims));
            _quoteLedger = quoteLedger ?? throw new ArgumentNullException(nameof(quoteLedger));
            _fulfillment = fulfillment ?? throw new ArgumentNullException(nameof(fulfillment));
            _frequency = frequency ?? throw new ArgumentNullException(nameof(frequency));
            _settings = settings ?? new AdPolicySettings();
            _remoteConfig = remoteConfig;
            _tracer = tracer;
        }

        public CapabilityReadiness CheckReadiness(string operation = null)
            => _presentation.CheckBaseReadiness(operation ?? "rewarded");

        public async UniTask<OperationResult> ShowQuotedAsync(RewardedAdRequest request, CancellationToken ct = default)
        {
            var opId = request.OperationId;
            if (ct.IsCancellationRequested) return OperationResult.Cancelled(opId.Value);
            if (!opId.IsValid) return OperationResult.Rejected(ErrorCode.InvalidArgument);
            if (_claims.HasClaimed(opId)) return OperationResult.Completed(opId.Value);

            var readiness = CheckReadiness("rewarded");
            if (!readiness.IsReady) return OperationResult.Unavailable(readiness.Reason);

            var policyVersion = _settings.ResolvePolicyVersion(_remoteConfig);

            // Step 1: Freeze multi-item reward quote in CommercialLedger BEFORE ad dispatch
            var quote = _quoteLedger.Find(opId.Value);
            if (quote == null)
            {
                quote = FrozenRewardQuote.FromRequest(
                    opId.Value,
                    request.Placement,
                    policyVersion,
                    request.BaseReward,
                    request.MultiplierPercent,
                    request.BonusReward);
                using var ledBatch = _save.BeginBatch(SaveBucket.CommercialLedger);
                _quoteLedger.Freeze(ledBatch, quote);
                var freezeCommit = _save.Commit(ledBatch);
                if (!freezeCommit.Succeeded) return freezeCommit.ToOperationResult(opId.Value);
            }
            else if (quote.State != FrozenQuoteState.Pending && quote.State != FrozenQuoteState.Fulfilled)
            {
                using var ledBatch = _save.BeginBatch(SaveBucket.CommercialLedger);
                _quoteLedger.UpdateState(ledBatch, opId.Value, FrozenQuoteState.Pending);
                var resetCommit = _save.Commit(ledBatch);
                if (!resetCommit.Succeeded) return resetCommit.ToOperationResult(opId.Value);
            }

            _tracer?.Record(opId, "quote_frozen", $"{quote.Items.Count}item(s)@{quote.PolicyVersion}");

            // Step 2: Guarded dispatch detached from caller UI CancellationToken
            _tracer?.Record(opId, "ad_dispatched", request.Placement);
            var adRes = await _presentation.DispatchRewardedAsync(request.Placement, opId);
            _tracer?.Record(opId, "ad_callback", adRes.Status.ToString());

            // Step 3: Honest state recording
            if (adRes.IsPendingRecovery)
            {
                if (!adRes.Reason.Equals(ErrorCode.OwnerChanged))
                    UpdateQuoteState(opId.Value, FrozenQuoteState.Unconfirmed);
                return OperationResult.PendingRecovery(
                    adRes.Reason.Equals(ErrorCode.OwnerChanged) ? ErrorCode.OwnerChanged : new ErrorCode("ad_unconfirmed"),
                    opId.Value);
            }
            if (!adRes.Succeeded)
            {
                UpdateQuoteState(opId.Value, FrozenQuoteState.Cancelled);
                return adRes;
            }

            // Step 4: Crash-safe two-phase idempotent fulfillment detached from caller UI CancellationToken!
            // Coalesce RecordRewardedInBatch into the HotProgress commit and FrozenQuoteState.Fulfilled into
            // the CommercialLedger MarkApplied commit to avoid redundant disk fsyncs.
            var frozenSpec = quote.ToRewardSpec();
            var recordedCooldown = false;
            var markedFulfilled = false;
            if (frozenSpec != null && frozenSpec.Items.Count > 0)
            {
                var fulfillRes = await _fulfillment.FulfillRewardAsync(
                    opId,
                    "rewarded_ad:" + quote.Placement,
                    frozenSpec,
                    _presentation.TransactionToken,
                    onHotProgressBatch: hotBatch =>
                    {
                        _frequency.RecordRewardedInBatch(hotBatch);
                        recordedCooldown = true;
                    },
                    onMarkAppliedBatch: ledBatch =>
                    {
                        _quoteLedger.UpdateState(ledBatch, opId.Value, FrozenQuoteState.Fulfilled);
                        markedFulfilled = true;
                    });
                if (!fulfillRes.Succeeded) return fulfillRes;
            }

            if (!recordedCooldown)
                _frequency.RecordRewardedShown();
            if (!markedFulfilled)
                UpdateQuoteState(opId.Value, FrozenQuoteState.Fulfilled);
            _tracer?.Record(opId, "quote_fulfilled", quote.Placement);
            return OperationResult.Completed(opId.Value);
        }

        /// <summary>
        /// Cold-restart recovery for interrupted rewarded ad quotes still left in Pending state:
        /// 1. Reconciles any staged MonetizationFulfillmentService entries first so crashes between Stage and HotProgress
        ///    converge cleanly to Fulfilled rather than being mislabeled Unconfirmed.
        /// 2. Transitions remaining claimed quotes to Fulfilled and unverified quotes honestly to Unconfirmed.
        /// </summary>
        public int RecoverPendingQuotes()
        {
            if (_save.RecoveryRequired) return 0;
            _fulfillment.ReconcileAllPending();
            if (_save.RecoveryRequired) return 0;

            var recovered = 0;
            using var batch = _save.BeginBatch(SaveBucket.CommercialLedger);
            var quotes = _quoteLedger.Quotes;
            var pendingOps = new List<string>();
            for (var i = 0; i < quotes.Count; i++)
                if (quotes[i].State == FrozenQuoteState.Pending)
                    pendingOps.Add(quotes[i].OperationId);

            for (var i = 0; i < pendingOps.Count; i++)
            {
                var opStr = pendingOps[i];
                var opId = OperationId.Parse(opStr);
                if (_claims.HasClaimed(opId))
                {
                    _quoteLedger.UpdateState(batch, opStr, FrozenQuoteState.Fulfilled);
                    _tracer?.Record(opId, "quote_recovered_fulfilled", opStr);
                    recovered++;
                }
                else if (_fulfillment.HasPending(opStr))
                {
                    // Durably staged earned reward failed local reconciliation (e.g. HotProgress capacity).
                    // Keep quote Pending so a subsequent recovery retries rather than mislabeling Unconfirmed.
                    continue;
                }
                else
                {
                    _quoteLedger.UpdateState(batch, opStr, FrozenQuoteState.Unconfirmed);
                    _tracer?.Record(opId, "quote_recovered_unconfirmed", opStr);
                    recovered++;
                }
            }

            if (recovered > 0) _save.Commit(batch);
            return recovered;
        }

        private void UpdateQuoteState(string opId, FrozenQuoteState state)
        {
            using var batch = _save.BeginBatch(SaveBucket.CommercialLedger);
            _quoteLedger.UpdateState(batch, opId, state);
            _save.Commit(batch);
        }
    }
}

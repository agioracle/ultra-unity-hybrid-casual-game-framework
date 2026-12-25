using System;
using System.Buffers;
using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using HCGF.Commerce.Opportunities;
using HCGF.Commerce.Purchases;
using HCGF.Contracts.Analytics;
using HCGF.Contracts.Commerce;
using HCGF.Contracts.Config;
using HCGF.Contracts.Debug;
using HCGF.Contracts.Economy;
using HCGF.Contracts.Lifecycle;
using HCGF.Contracts.Save;
using HCGF.Kernel.Identity;
using HCGF.Kernel.Results;
using HCGF.Kernel.Time;
using HCGF.Runtime.Lifecycle;

namespace HCGF.Commerce.Ads
{
    public enum FrozenQuoteState : byte
    {
        Pending = 0,
        Fulfilled = 1,
        Unconfirmed = 2,
        Cancelled = 3
    }

    /// <summary>
    /// Frozen reward commitment persisted to CommercialLedger BEFORE dispatching a rewarded ad.
    /// Guarantees fulfillment honors the exact promised reward even if remote config changes mid-ad.
    /// </summary>
    public sealed class FrozenRewardQuote
    {
        public string OperationId { get; set; }
        public string Placement { get; set; }
        public string PolicyVersion { get; set; }
        public string BaseItemId { get; set; }
        public long BaseAmount { get; set; }
        public int MultiplierPercent { get; set; } = 100;
        public long ExtraAmount { get; set; }
        public FrozenQuoteState State { get; set; }

        public long ComputeTotalAmount()
        {
            var scaled = HCGF.Kernel.Math.SafeMath.TryMul(BaseAmount, MultiplierPercent, out var prod)
                ? prod / 100L
                : long.MaxValue;
            return HCGF.Kernel.Math.SafeMath.SaturatingAdd(scaled, ExtraAmount);
        }
    }

    public sealed class FrozenQuoteLedgerModel : ISaveableModel
    {
        public const string Key = "hcgf.commerce.frozen_quotes";
        private readonly List<FrozenRewardQuote> _quotes = new List<FrozenRewardQuote>();

        public string SaveKey => Key;
        public int SchemaVersion => 1;
        public SaveBucket Bucket => SaveBucket.CommercialLedger;
        public IReadOnlyList<FrozenRewardQuote> Quotes => _quotes;

        public FrozenRewardQuote Find(string operationId)
        {
            for (var i = 0; i < _quotes.Count; i++)
                if (string.Equals(_quotes[i].OperationId, operationId, StringComparison.Ordinal))
                    return _quotes[i];
            return null;
        }

        public void Freeze(ISaveBatch commercialBatch, FrozenRewardQuote quote)
        {
            if (commercialBatch.Bucket != SaveBucket.CommercialLedger)
                throw new InvalidOperationException("FrozenRewardQuote must persist in CommercialLedger.");
            if (Find(quote.OperationId) != null) return;
            commercialBatch.MarkDirty(this);
            _quotes.Add(quote);
        }

        public void UpdateState(ISaveBatch commercialBatch, string operationId, FrozenQuoteState state)
        {
            if (commercialBatch.Bucket != SaveBucket.CommercialLedger)
                throw new InvalidOperationException("FrozenRewardQuote state must persist in CommercialLedger.");
            var q = Find(operationId);
            if (q == null || q.State == state) return;
            commercialBatch.MarkDirty(this);
            q.State = state;
            PruneOldCompletedQuotes();
        }

        private void PruneOldCompletedQuotes()
        {
            const int maxCompleted = 64;
            var completedCount = 0;
            for (var i = 0; i < _quotes.Count; i++)
                if (_quotes[i].State != FrozenQuoteState.Pending) completedCount++;

            var excess = completedCount - maxCompleted;
            for (var i = 0; i < _quotes.Count && excess > 0;)
            {
                if (_quotes[i].State != FrozenQuoteState.Pending)
                {
                    _quotes.RemoveAt(i);
                    excess--;
                }
                else i++;
            }
        }

        public void ResetToDefault() => _quotes.Clear();

        public void Serialize(IBufferWriter<byte> w)
        {
            SaveBinaryIO.WriteInt32(w, _quotes.Count);
            for (var i = 0; i < _quotes.Count; i++)
            {
                var q = _quotes[i];
                SaveBinaryIO.WriteString(w, q.OperationId);
                SaveBinaryIO.WriteString(w, q.Placement);
                SaveBinaryIO.WriteString(w, q.PolicyVersion);
                SaveBinaryIO.WriteString(w, q.BaseItemId);
                SaveBinaryIO.WriteInt64(w, q.BaseAmount);
                SaveBinaryIO.WriteInt32(w, q.MultiplierPercent);
                SaveBinaryIO.WriteInt64(w, q.ExtraAmount);
                SaveBinaryIO.WriteByte(w, (byte)q.State);
            }
        }

        public void Deserialize(ReadOnlySpan<byte> p, int schemaVersion)
        {
            ResetToDefault();
            var off = 0;
            if (!SaveBinaryIO.TryReadInt32(p, ref off, out var count) || count < 0) return;
            for (var i = 0; i < count; i++)
            {
                if (!SaveBinaryIO.TryReadString(p, ref off, out var opId)) break;
                if (!SaveBinaryIO.TryReadString(p, ref off, out var placement)) break;
                if (!SaveBinaryIO.TryReadString(p, ref off, out var policyVer)) break;
                if (!SaveBinaryIO.TryReadString(p, ref off, out var itemId)) break;
                if (!SaveBinaryIO.TryReadInt64(p, ref off, out var baseAmt)) break;
                if (!SaveBinaryIO.TryReadInt32(p, ref off, out var mult)) break;
                if (!SaveBinaryIO.TryReadInt64(p, ref off, out var extra)) break;
                if (!SaveBinaryIO.TryReadByte(p, ref off, out var st)) break;

                _quotes.Add(new FrozenRewardQuote
                {
                    OperationId = opId,
                    Placement = placement,
                    PolicyVersion = policyVer,
                    BaseItemId = itemId,
                    BaseAmount = baseAmt,
                    MultiplierPercent = mult,
                    ExtraAmount = extra,
                    State = (FrozenQuoteState)st
                });
            }
        }
    }

    /// <summary>
    /// Persisted daily ad cap and cooldown timestamps in HotProgress so daily limits
    /// and post-rewarded suppression survive app restarts.
    /// </summary>
    public sealed class AdPolicyStateModel : ISaveableModel
    {
        public const string Key = "hcgf.commerce.ad_policy_state";
        public string SaveKey => Key;
        public int SchemaVersion => 1;
        public SaveBucket Bucket => SaveBucket.HotProgress;

        public long DailyBucketDay { get; private set; } = -1;
        public int DailyInterstitialCount { get; private set; }
        public long LastInterstitialUtcMs { get; private set; } = long.MinValue;
        public long LastRewardedUtcMs { get; private set; } = long.MinValue;

        public void EnsureDayBucket(ISaveBatch hotBatch, long day)
        {
            if (DailyBucketDay == day) return;
            hotBatch?.MarkDirty(this);
            DailyBucketDay = day;
            DailyInterstitialCount = 0;
        }

        public void RecordInterstitial(ISaveBatch hotBatch, long day, long utcMs)
        {
            hotBatch?.MarkDirty(this);
            if (DailyBucketDay != day)
            {
                DailyBucketDay = day;
                DailyInterstitialCount = 0;
            }
            DailyInterstitialCount++;
            LastInterstitialUtcMs = utcMs;
        }

        public void RecordRewarded(ISaveBatch hotBatch, long utcMs)
        {
            hotBatch?.MarkDirty(this);
            LastRewardedUtcMs = utcMs;
        }

        public void ResetToDefault()
        {
            DailyBucketDay = -1;
            DailyInterstitialCount = 0;
            LastInterstitialUtcMs = long.MinValue;
            LastRewardedUtcMs = long.MinValue;
        }

        public void Serialize(IBufferWriter<byte> w)
        {
            SaveBinaryIO.WriteInt64(w, DailyBucketDay);
            SaveBinaryIO.WriteInt32(w, DailyInterstitialCount);
            SaveBinaryIO.WriteInt64(w, LastInterstitialUtcMs);
            SaveBinaryIO.WriteInt64(w, LastRewardedUtcMs);
        }

        public void Deserialize(ReadOnlySpan<byte> p, int schemaVersion)
        {
            ResetToDefault();
            var off = 0;
            if (!SaveBinaryIO.TryReadInt64(p, ref off, out var day)) return;
            if (!SaveBinaryIO.TryReadInt32(p, ref off, out var count)) return;
            if (!SaveBinaryIO.TryReadInt64(p, ref off, out var lastInt)) return;
            if (!SaveBinaryIO.TryReadInt64(p, ref off, out var lastRew)) return;
            DailyBucketDay = day;
            DailyInterstitialCount = count < 0 ? 0 : count;
            LastInterstitialUtcMs = lastInt;
            LastRewardedUtcMs = lastRew;
        }
    }

    /// <summary>
    /// Full commercial AdService implementing:
    /// - Explainable AdDecisionTrace (Consent, EmergencySwitch, NoAds entitlement, Cooldown, PostRewardedCooldown, Session/Daily Cap, Provider readiness)
    /// - Persisted daily caps via AdPolicyStateModel and RemoteConfig runtime policy overrides
    /// - ShowGuardedAsync re-entrancy mutex + AudioInterruptEvent bracketing + TransactionScope detachment
    /// - FrozenRewardQuote persistence in CommercialLedger BEFORE ad dispatch + RecoverPendingQuotes
    /// - Honest Unconfirmed status when interrupted without provider receipt
    /// - Banner visibility control delegating to IBannerAdProvider and suppressed by NoAds entitlement
    /// </summary>
    public sealed class CommercialAdService : ICommercialAdService, IDisposable
    {
        private readonly IAdMediationProvider _provider;
        private readonly ISaveService _save;
        private readonly ILocalClaimLedger _claims;
        private readonly FrozenQuoteLedgerModel _quoteLedger;
        private readonly EntitlementLedgerModel _entitlements;
        private readonly IConsentService _consent;
        private readonly IClock _clock;
        private readonly IEventBus _eventBus;
        private readonly IRemoteConfigService _remoteConfig;
        private readonly IOperationTracer _tracer;
        private readonly AdPolicyConfig _policy;
        private readonly IRewardFulfillmentPort _fulfillment;
        private readonly IReadOnlyList<IAttributionProvider> _attributions;
        private readonly ISimulationFaultSource _faults;
        private readonly AdPolicyStateModel _policyState;
        private readonly LifecycleScopeRegistry _scopes;
        private readonly IPlayerSession _session;
        private PlayerSessionSnapshot _lastObservedSession;

        private bool _isShowing;
        private long _lastInterstitialMs = long.MinValue;
        private long _lastRewardedMs = long.MinValue;
        private int _sessionInterstitialCount;
        private int _dailyInterstitialCount;
        private long _dailyBucketDay = -1;

        public bool IsBannerVisible { get; private set; }
        public AdDecisionTrace LastDecisionTrace { get; private set; }
        public int CurrentPlayerLevel { get; set; } = 10;
        public bool TutorialCompleted { get; set; } = true;

        public CommercialAdService(
            IAdMediationProvider provider,
            ISaveService save,
            ILocalClaimLedger claims,
            FrozenQuoteLedgerModel quoteLedger,
            EntitlementLedgerModel entitlements = null,
            IConsentService consent = null,
            IClock clock = null,
            IEventBus eventBus = null,
            IRemoteConfigService remoteConfig = null,
            IOperationTracer tracer = null,
            AdPolicyConfig policy = null,
            IRewardFulfillmentPort fulfillment = null,
            IEnumerable<IAttributionProvider> attributions = null,
            ISimulationFaultSource faults = null,
            AdPolicyStateModel policyState = null,
            LifecycleScopeRegistry scopes = null,
            IPlayerSession session = null)
        {
            _provider = provider ?? throw new ArgumentNullException(nameof(provider));
            _save = save ?? throw new ArgumentNullException(nameof(save));
            _claims = claims ?? throw new ArgumentNullException(nameof(claims));
            _quoteLedger = quoteLedger ?? throw new ArgumentNullException(nameof(quoteLedger));
            _entitlements = entitlements;
            _consent = consent;
            _clock = clock;
            _eventBus = eventBus;
            _remoteConfig = remoteConfig;
            _tracer = tracer;
            _policy = policy ?? new AdPolicyConfig();
            _fulfillment = fulfillment;
            _attributions = attributions == null ? Array.Empty<IAttributionProvider>() : new List<IAttributionProvider>(attributions);
            _faults = faults;
            _policyState = policyState;
            _scopes = scopes;
            _session = session;
            if (_session != null)
                _lastObservedSession = _session.Current;
            _provider.RevenueObserved += OnProviderRevenueObserved;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            HcgfLiveDiagnosticsBridge.QueryAdDecisionTrace = FormatLastDecisionTrace;
#endif
        }

        private void ResetCountersIfSessionChanged()
        {
            if (_session == null) return;
            var cur = _session.Current;
            if (cur.Equals(_lastObservedSession)) return;
            _lastObservedSession = cur;
            _sessionInterstitialCount = 0;
            _dailyInterstitialCount = 0;
            _dailyBucketDay = -1;
            _lastInterstitialMs = long.MinValue;
            _lastRewardedMs = long.MinValue;
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        private IReadOnlyList<string> FormatLastDecisionTrace()
        {
            var t = LastDecisionTrace;
            if (t == null) return Array.Empty<string>();
            var lines = new List<string>(t.Steps.Count + 1)
            {
                $"[{t.PolicyVersion}] {t.Opportunity}/{t.Placement} -> {(t.Allowed ? "ALLOWED" : "BLOCKED")}"
            };
            for (var i = 0; i < t.Steps.Count; i++)
            {
                var s = t.Steps[i];
                lines.Add($"  [{(s.Passed ? "PASS" : "FAIL")}] {s.RuleName}: {s.Detail}");
            }
            return lines;
        }
#endif

        private void OnProviderRevenueObserved(AdRevenueInfo info)
        {
            var copy = info;
            MultiProviderFanout.InvokeEach(_attributions, a => a.ReportAdRevenue(in copy));
        }

        public void Dispose()
        {
            _provider.RevenueObserved -= OnProviderRevenueObserved;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            HcgfLiveDiagnosticsBridge.QueryAdDecisionTrace = null;
#endif
        }

        public CapabilityReadiness CheckReadiness(string operation = null)
        {
            if (_faults != null && _faults.IsActive && _faults.Current.SimulateOffline)
                return CapabilityReadiness.Of(CapabilityReadinessStatus.Disabled, ErrorCode.NetworkUnavailable);
            if (_remoteConfig != null && _remoteConfig.IsEmergencyStopped("kill_ads"))
                return CapabilityReadiness.Of(CapabilityReadinessStatus.Disabled, ErrorCode.Disabled);
            if (_consent != null && !_consent.AllowsThirdPartySdks)
                return CapabilityReadiness.Of(CapabilityReadinessStatus.ConsentRequired, ErrorCode.ConsentRequired);
            if (_isShowing)
                return CapabilityReadiness.Of(CapabilityReadinessStatus.Busy, ErrorCode.Busy);
            return _provider.CheckReadiness(operation);
        }

        public bool TryShowBanner(string placement = "banner_default")
        {
            if (HasNoAds() || !CheckReadiness("banner").IsReady)
            {
                HideBanner();
                return false;
            }
            if (_provider is IBannerAdProvider banner)
            {
                IsBannerVisible = banner.ShowBanner(placement ?? "banner_default");
                return IsBannerVisible;
            }
            IsBannerVisible = true;
            return true;
        }

        public void HideBanner()
        {
            IsBannerVisible = false;
            if (_provider is IBannerAdProvider banner)
                banner.HideBanner();
        }

        public AdDecisionTrace EvaluateInterstitial(string opportunity, string placement)
        {
            ResetCountersIfSessionChanged();
            var steps = new List<AdDecisionStep>(10);
            var allowed = true;

            void Check(string rule, bool pass, string detail)
            {
                steps.Add(new AdDecisionStep(rule, pass, detail));
                if (!pass) allowed = false;
            }

            var policyVersion = GetRemoteString("ad.policy_version", _policy.PolicyVersion);
            var cooldownSec = GetRemoteInt("ad.interstitial_cooldown_sec", _policy.InterstitialCooldownSeconds);
            var postRewardedSec = GetRemoteInt("ad.post_rewarded_cooldown_sec", _policy.PostRewardedCooldownSeconds);
            var maxSession = GetRemoteInt("ad.max_per_session", _policy.InterstitialMaxPerSession);
            var maxDaily = GetRemoteInt("ad.max_per_day", _policy.InterstitialMaxPerDay);
            var minLevel = GetRemoteInt("ad.min_level", _policy.MinLevelForInterstitial);

            Check("EmergencySwitch", _remoteConfig == null || !_remoteConfig.IsEmergencyStopped("kill_ads"), "kill_ads");
            Check("PrivacyConsent", _consent == null || _consent.AllowsThirdPartySdks, _consent?.CurrentState.ToString() ?? "Implicit");
            Check("NoAdsEntitlement", !HasNoAds(), _policy.NoAdsEntitlementId);
            Check("TutorialCompleted", !_policy.RequireTutorialCompleted || TutorialCompleted, TutorialCompleted ? "completed" : "tutorial_active");
            Check("MinLevel", CurrentPlayerLevel >= minLevel, $"level={CurrentPlayerLevel}>={minLevel}");
            Check("Reentrancy", !_isShowing, _isShowing ? "busy" : "idle");

            var nowMs = _clock?.MonotonicMilliseconds ?? 0L;
            var utcMs = _clock?.UtcNowMilliseconds ?? 0L;
            var cooldownOk = _lastInterstitialMs == long.MinValue || (nowMs - _lastInterstitialMs) >= cooldownSec * 1000L;
            if (cooldownOk && _clock != null && _policyState != null &&
                _policyState.LastInterstitialUtcMs != long.MinValue && utcMs >= _policyState.LastInterstitialUtcMs)
            {
                cooldownOk = (utcMs - _policyState.LastInterstitialUtcMs) >= cooldownSec * 1000L;
            }
            Check("Cooldown", cooldownOk, $"cooldownSec={cooldownSec}");

            var postRewardedOk = _lastRewardedMs == long.MinValue || (nowMs - _lastRewardedMs) >= postRewardedSec * 1000L;
            if (postRewardedOk && _clock != null && _policyState != null &&
                _policyState.LastRewardedUtcMs != long.MinValue && utcMs >= _policyState.LastRewardedUtcMs)
            {
                postRewardedOk = (utcMs - _policyState.LastRewardedUtcMs) >= postRewardedSec * 1000L;
            }
            Check("PostRewardedCooldown", postRewardedOk, $"postRewardedSec={postRewardedSec}");

            RefreshDayBucket();
            var dailyCount = EffectiveDailyCount();
            Check("SessionCap", _sessionInterstitialCount < maxSession, $"{_sessionInterstitialCount}/{maxSession}");
            Check("DailyCap", dailyCount < maxDaily, $"{dailyCount}/{maxDaily}");

            var provReady = _provider.CheckReadiness("interstitial");
            Check("ProviderReadiness", provReady.IsReady, provReady.Status.ToString());

            var trace = new AdDecisionTrace(opportunity, placement, policyVersion, allowed, steps);
            LastDecisionTrace = trace;
            return trace;
        }

        public async UniTask<OperationResult> TryShowInterstitialAsync(string opportunity, string placement, CancellationToken ct = default)
        {
            if (ct.IsCancellationRequested) return OperationResult.Cancelled();
            var trace = EvaluateInterstitial(opportunity, placement);
            if (!trace.Allowed)
                return OperationResult.Rejected(ErrorCode.PolicySuppressed, trace.PolicyVersion);

            _isShowing = true;
            _eventBus?.Publish(new AudioInterruptEvent(true));
            var txToken = _scopes?.TransactionScope?.Token ?? CancellationToken.None;
            try
            {
                var res = await _provider.ShowInterstitialAsync(placement, txToken);
                if (res.Succeeded)
                {
                    _lastInterstitialMs = _clock?.MonotonicMilliseconds ?? 0L;
                    _sessionInterstitialCount++;
                    _dailyInterstitialCount++;
                    PersistInterstitialCount();
                }
                return res;
            }
            finally
            {
                _isShowing = false;
                _eventBus?.Publish(new AudioInterruptEvent(false));
            }
        }

        public async UniTask<OperationResult> ShowRewardedAsync(
            string placement,
            OperationId operationId,
            Func<ISaveBatch, bool> prepareLocalReward,
            CancellationToken ct = default)
        {
            if (ct.IsCancellationRequested) return OperationResult.Cancelled(operationId.Value);
            if (!operationId.IsValid) return OperationResult.Rejected(ErrorCode.InvalidArgument);
            if (_claims.HasClaimed(operationId)) return OperationResult.Completed(operationId.Value);
            var readiness = CheckReadiness("rewarded");
            if (!readiness.IsReady) return OperationResult.Unavailable(readiness.Reason);

            var ownerSnapshot = _session != null ? _session.Current : default;
            var trackOwner = _session != null;
            _isShowing = true;
            _eventBus?.Publish(new AudioInterruptEvent(true));
            _tracer?.Record(operationId, "ad_dispatched", placement);
            // Detach ad callback & reward settlement from caller UI CancellationToken so closing a window cannot drop a reward.
            var txToken = _scopes?.TransactionScope?.Token ?? CancellationToken.None;
            try
            {
                var adRes = await _provider.ShowRewardedAsync(placement, operationId, txToken);
                _tracer?.Record(operationId, "ad_callback", adRes.Status.ToString());
                if (!adRes.Succeeded) return adRes;
                if (trackOwner && !_session.IsCurrent(ownerSnapshot))
                    return OperationResult.PendingRecovery(ErrorCode.OwnerChanged, operationId.Value);

                using (var batch = _save.BeginBatch(SaveBucket.HotProgress))
                {
                    if (!_claims.TryReserveOnce(batch, operationId))
                        return OperationResult.Completed(operationId.Value);
                    if (prepareLocalReward != null && !prepareLocalReward(batch))
                        return OperationResult.Rejected(ErrorCode.Unknown, operationId.Value);
                    _policyState?.RecordRewarded(batch, _clock?.UtcNowMilliseconds ?? 0L);
                    var commit = _save.Commit(batch);
                    if (commit.Succeeded)
                        _lastRewardedMs = _clock?.MonotonicMilliseconds ?? 0L;
                    _tracer?.Record(operationId, "reward_committed", commit.Status.ToString());
                    return commit.ToOperationResult(operationId.Value);
                }
            }
            finally
            {
                _isShowing = false;
                _eventBus?.Publish(new AudioInterruptEvent(false));
            }
        }

        /// <summary>
        /// Commercial FrozenQuote rewarded ad flow:
        /// 1. Persists FrozenRewardQuote into CommercialLedger BEFORE ad dispatch.
        /// 2. Dispatches guarded rewarded ad detached from caller UI CT with audio interrupt bracketing.
        /// 3. Fulfills strictly by the ORIGINAL frozen quote (immune to mid-ad config changes).
        /// 4. Marks PendingRecovery/interrupted callbacks honestly as Unconfirmed.
        /// </summary>
        public async UniTask<OperationResult> ShowQuotedRewardedAsync(
            string placement,
            OperationId operationId,
            string itemId,
            long baseAmount,
            int multiplierPercent = 100,
            long extraAmount = 0,
            CancellationToken ct = default)
        {
            if (ct.IsCancellationRequested) return OperationResult.Cancelled(operationId.Value);
            if (!operationId.IsValid) return OperationResult.Rejected(ErrorCode.InvalidArgument);
            if (_claims.HasClaimed(operationId)) return OperationResult.Completed(operationId.Value);
            var readiness = CheckReadiness("rewarded");
            if (!readiness.IsReady) return OperationResult.Unavailable(readiness.Reason);

            var policyVersion = GetRemoteString("ad.policy_version", _policy.PolicyVersion);

            // Step 1: Freeze reward quote BEFORE ad dispatch
            var quote = _quoteLedger.Find(operationId.Value);
            if (quote == null)
            {
                quote = new FrozenRewardQuote
                {
                    OperationId = operationId.Value,
                    Placement = placement ?? string.Empty,
                    PolicyVersion = policyVersion,
                    BaseItemId = itemId,
                    BaseAmount = baseAmount,
                    MultiplierPercent = multiplierPercent,
                    ExtraAmount = extraAmount,
                    State = FrozenQuoteState.Pending
                };
                using (var ledBatch = _save.BeginBatch(SaveBucket.CommercialLedger))
                {
                    _quoteLedger.Freeze(ledBatch, quote);
                    var freezeCommit = _save.Commit(ledBatch);
                    if (!freezeCommit.Succeeded) return freezeCommit.ToOperationResult(operationId.Value);
                }
            }
            _tracer?.Record(operationId, "quote_frozen", $"{quote.BaseItemId}:{quote.ComputeTotalAmount()}@{quote.PolicyVersion}");

            // Step 2: Guarded dispatch detached from UI CancellationToken
            var ownerSnapshot = _session != null ? _session.Current : default;
            var trackOwner = _session != null;
            _isShowing = true;
            _eventBus?.Publish(new AudioInterruptEvent(true));
            _tracer?.Record(operationId, "ad_dispatched", placement);
            var txToken = _scopes?.TransactionScope?.Token ?? CancellationToken.None;
            OperationResult adRes;
            try
            {
                adRes = await _provider.ShowRewardedAsync(placement, operationId, txToken);
            }
            finally
            {
                _isShowing = false;
                _eventBus?.Publish(new AudioInterruptEvent(false));
            }
            _tracer?.Record(operationId, "ad_callback", adRes.Status.ToString());
            if (trackOwner && !_session.IsCurrent(ownerSnapshot))
                return OperationResult.PendingRecovery(ErrorCode.OwnerChanged, operationId.Value);

            // Step 3: Honest state recording
            if (adRes.IsPendingRecovery)
            {
                UpdateQuoteState(operationId.Value, FrozenQuoteState.Unconfirmed);
                return OperationResult.PendingRecovery(new ErrorCode("ad_unconfirmed"), operationId.Value);
            }
            if (!adRes.Succeeded)
            {
                UpdateQuoteState(operationId.Value, FrozenQuoteState.Cancelled);
                return adRes;
            }

            // Step 4: Fulfill strictly using the original FrozenRewardQuote amount
            var frozenTotal = quote.ComputeTotalAmount();
            if (frozenTotal > 0 && _fulfillment == null)
                return OperationResult.Unavailable(ErrorCode.NotReady);

            using (var hotBatch = _save.BeginBatch(SaveBucket.HotProgress))
            {
                if (_claims.TryReserveOnce(hotBatch, operationId) && frozenTotal > 0)
                {
                    var grant = _fulfillment.PrepareGrantLocal(
                        hotBatch,
                        RewardSpec.Local(quote.BaseItemId, frozenTotal),
                        "rewarded_ad:" + quote.Placement,
                        operationId);
                    if (!grant.Succeeded) return grant;
                }
                _policyState?.RecordRewarded(hotBatch, _clock?.UtcNowMilliseconds ?? 0L);
                var hotCommit = _save.Commit(hotBatch);
                if (!hotCommit.Succeeded) return hotCommit.ToOperationResult(operationId.Value);
            }

            UpdateQuoteState(operationId.Value, FrozenQuoteState.Fulfilled);
            _lastRewardedMs = _clock?.MonotonicMilliseconds ?? 0L;
            _tracer?.Record(operationId, "quote_fulfilled", $"{quote.BaseItemId}:{frozenTotal}");
            return OperationResult.Completed(operationId.Value);
        }

        /// <summary>
        /// Cold-restart recovery for interrupted rewarded ad quotes still left in Pending state.
        /// Transitions them honestly to Unconfirmed without granting unverified rewards.
        /// </summary>
        public int RecoverPendingQuotes()
        {
            var recovered = 0;
            using (var batch = _save.BeginBatch(SaveBucket.CommercialLedger))
            {
                var quotes = _quoteLedger.Quotes;
                for (var i = 0; i < quotes.Count; i++)
                {
                    if (quotes[i].State == FrozenQuoteState.Pending)
                    {
                        _quoteLedger.UpdateState(batch, quotes[i].OperationId, FrozenQuoteState.Unconfirmed);
                        _tracer?.Record(OperationId.Parse(quotes[i].OperationId), "quote_recovered_unconfirmed", quotes[i].Placement);
                        recovered++;
                    }
                }
                if (recovered > 0) _save.Commit(batch);
            }
            return recovered;
        }

        private void UpdateQuoteState(string opId, FrozenQuoteState state)
        {
            using (var batch = _save.BeginBatch(SaveBucket.CommercialLedger))
            {
                _quoteLedger.UpdateState(batch, opId, state);
                _save.Commit(batch);
            }
        }

        private bool HasNoAds()
            => _entitlements != null && _entitlements.HasEntitlement(_policy.NoAdsEntitlementId);

        private void RefreshDayBucket()
        {
            var utcMs = _clock?.UtcNowMilliseconds ?? 0L;
            var day = utcMs / 86_400_000L;
            if (day != _dailyBucketDay)
            {
                _dailyBucketDay = day;
                _dailyInterstitialCount = (_policyState != null && _policyState.DailyBucketDay == day)
                    ? _policyState.DailyInterstitialCount
                    : 0;
            }
        }

        private int EffectiveDailyCount()
        {
            if (_policyState != null && _policyState.DailyBucketDay == _dailyBucketDay)
                return Math.Max(_dailyInterstitialCount, _policyState.DailyInterstitialCount);
            return _dailyInterstitialCount;
        }

        private void PersistInterstitialCount()
        {
            if (_policyState == null) return;
            var utcMs = _clock?.UtcNowMilliseconds ?? 0L;
            var day = utcMs / 86_400_000L;
            using (var batch = _save.BeginBatch(SaveBucket.HotProgress))
            {
                _policyState.RecordInterstitial(batch, day, utcMs);
                _save.Commit(batch);
            }
        }

        private int GetRemoteInt(string key, int fallback)
            => _remoteConfig != null ? _remoteConfig.GetInt(key, fallback) : fallback;

        private string GetRemoteString(string key, string fallback)
            => _remoteConfig != null ? _remoteConfig.GetString(key, fallback) : fallback;
    }
}

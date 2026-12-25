using System;
using System.Buffers;
using System.Threading;
using Cysharp.Threading.Tasks;
using Game.Core;
using Game.Core.Configs.Generated;
using HCGF.Contracts.Commerce;
using HCGF.Contracts.Config;
using HCGF.Contracts.Debug;
using HCGF.Contracts.Economy;
using HCGF.Contracts.Feedback;
using HCGF.Contracts.Save;
using HCGF.Contracts.UI;
using HCGF.Kernel.Identity;
using HCGF.Kernel.Results;
using R3;

namespace Game.Features.OrbitMerge
{
    public sealed class OrbitMergeSaveModel : ISaveableModel
    {
        public const string Key = "game.orbitmerge.board";
        public string SaveKey => Key;
        public int SchemaVersion => 1;
        public SaveBucket Bucket => SaveBucket.HotProgress;

        public int Score { get; private set; }
        public int TotalMerges { get; private set; }
        public int[] Cells { get; } = new int[OrbitMergeBoard.CellCount];

        public void SaveFrom(ISaveBatch batch, OrbitMergeBoard board)
        {
            if (batch == null || batch.Bucket != SaveBucket.HotProgress)
                throw new InvalidOperationException("OrbitMergeSaveModel requires HotProgress batch.");
            batch.MarkDirty(this);
            Score = board.Score;
            TotalMerges = board.TotalMerges;
            for (var i = 0; i < OrbitMergeBoard.CellCount; i++)
                Cells[i] = board.GetCell(i);
        }

        public void ResetToDefault()
        {
            Score = 0;
            TotalMerges = 0;
            Array.Clear(Cells, 0, Cells.Length);
        }

        public void Serialize(IBufferWriter<byte> w)
        {
            SaveBinaryIO.WriteInt32(w, Score);
            SaveBinaryIO.WriteInt32(w, TotalMerges);
            for (var i = 0; i < OrbitMergeBoard.CellCount; i++)
                SaveBinaryIO.WriteInt32(w, Cells[i]);
        }

        public void Deserialize(ReadOnlySpan<byte> p, int schemaVersion)
        {
            ResetToDefault();
            var off = 0;
            if (SaveBinaryIO.TryReadInt32(p, ref off, out var s)) Score = s;
            if (SaveBinaryIO.TryReadInt32(p, ref off, out var m)) TotalMerges = m;
            for (var i = 0; i < OrbitMergeBoard.CellCount; i++)
                if (SaveBinaryIO.TryReadInt32(p, ref off, out var c)) Cells[i] = c;
        }
    }

    public readonly struct OrbitMergeHudState
    {
        public string Title { get; }
        public int Score { get; }
        public int TargetScore { get; }
        public long Coins { get; }
        public long PaidGems { get; }
        public bool HasNoAds { get; }
        public bool ConsentGranted { get; }
        public bool CanUndo { get; }
        public string Language { get; }
        public string Status { get; }
        public int[] Cells { get; }

        public OrbitMergeHudState(
            string title, int score, int targetScore, long coins, long paidGems,
            bool hasNoAds, bool consentGranted, bool canUndo, string language, string status, int[] cells)
        {
            Title = title;
            Score = score;
            TargetScore = targetScore;
            Coins = coins;
            PaidGems = paidGems;
            HasNoAds = hasNoAds;
            ConsentGranted = consentGranted;
            CanUndo = canUndo;
            Language = language;
            Status = status;
            Cells = cells;
        }
    }

    /// <summary>
    /// L1 Flagship UseCase depending strictly on Game.Core + HCGF.Contracts (zero Runtime/VContainer/Commerce concrete types).
    /// Exposes an R3 ReadOnlyReactiveProperty&lt;OrbitMergeHudState&gt; for Passive MVP UI projection.
    /// </summary>
    public sealed class OrbitMergeUseCase : IDisposable
    {
        private readonly OrbitMergeBoard _board = new OrbitMergeBoard();
        private readonly OrbitMergeSaveModel _saveModel;
        private readonly ISaveService _save;
        private readonly ILocalClaimLedger _claims;
        private readonly IRewardFulfillmentPort _fulfillment;
        private readonly Func<string, long> _getCoins;
        private readonly Func<string, long> _getPaidGems;
        private readonly Func<string, bool> _hasEntitlement;
        private readonly Action<ConsentState> _applyConsent;
        private readonly IConfigService _config;
        private readonly ILocalizationService _loc;
        private readonly IConsentService _consent;
        private readonly ICommercialAdService _ads;
        private readonly IPurchaseService _purchases;
        private readonly Func<string, CancellationToken, UniTask<OperationResult<long>>> _pushCloudCas;
        private readonly IRedDotService _redDots;
        private readonly IToastService _toast;
        private readonly IDisposable _gmReg;
        private readonly ReactiveProperty<OrbitMergeHudState> _hudState;
        private string _status = "Ready";

        public ReadOnlyReactiveProperty<OrbitMergeHudState> HudState => _hudState;
        public OrbitMergeBoard Board => _board;

        public OrbitMergeUseCase(
            OrbitMergeSaveModel saveModel,
            ISaveService save,
            ILocalClaimLedger claims,
            IRewardFulfillmentPort fulfillment,
            Func<string, long> getCoins,
            Func<string, long> getPaidGems,
            Func<string, bool> hasEntitlement,
            Action<ConsentState> applyConsent,
            IConfigService config,
            ILocalizationService loc,
            IConsentService consent,
            ICommercialAdService ads,
            IPurchaseService purchases,
            Func<string, CancellationToken, UniTask<OperationResult<long>>> pushCloudCas,
            IRedDotService redDots,
            IToastService toast,
            IDebugCommandRegistry debugCommands = null)
        {
            _saveModel = saveModel ?? throw new ArgumentNullException(nameof(saveModel));
            _save = save ?? throw new ArgumentNullException(nameof(save));
            _claims = claims ?? throw new ArgumentNullException(nameof(claims));
            _fulfillment = fulfillment;
            _getCoins = getCoins;
            _getPaidGems = getPaidGems;
            _hasEntitlement = hasEntitlement;
            _applyConsent = applyConsent;
            _config = config;
            _loc = loc;
            _consent = consent;
            _ads = ads;
            _purchases = purchases;
            _pushCloudCas = pushCloudCas;
            _redDots = redDots;
            _toast = toast;

            _hudState = new ReactiveProperty<OrbitMergeHudState>(BuildSnapshot());
            _gmReg = debugCommands?.Register("Flagship", "GrantDebugCoins", () => GrantBonusCoins("gm", 500));
        }

        public void HydrateFromSave()
        {
            var hasSaved = _saveModel.Score > 0 || _saveModel.TotalMerges > 0;
            if (hasSaved)
                _board.LoadState(_saveModel.Score, _saveModel.TotalMerges, _saveModel.Cells);
            else
                _board.ResetSeed();
            _redDots?.SetCount("home/daily", 1);
            PublishState("Loaded");
        }

        public bool MergePair()
        {
            if (!_board.TryMergeFirstMatchingPair(out var tier, out var pts))
            {
                PublishState("No matching pair — spawned new tile");
                return false;
            }

            var opId = OperationId.Compose("merge", Guid.NewGuid().ToString("N"));
            using (var batch = _save.BeginBatch(SaveBucket.HotProgress))
            {
                _saveModel.SaveFrom(batch, _board);
                if (_claims.TryReserveOnce(batch, opId))
                    _fulfillment?.PrepareGrantLocal(batch, RewardSpec.Local("coins", pts), "merge:t" + tier, opId);
                _save.Commit(batch);
            }
            _toast?.Show($"Merged Tier {tier}! +{pts} Coins");
            PublishState($"Merged -> Tier {tier} (+{pts} coins)");
            return true;
        }

        public bool UndoLastMerge()
        {
            if (!_board.TryUndo())
            {
                PublishState("Nothing to undo");
                return false;
            }
            using (var batch = _save.BeginBatch(SaveBucket.HotProgress))
            {
                _saveModel.SaveFrom(batch, _board);
                _save.Commit(batch);
            }
            PublishState("Undid last merge");
            return true;
        }

        public void GrantPrivacyConsent(bool personalized)
        {
            _applyConsent?.Invoke(personalized ? ConsentState.GrantedPersonalized : ConsentState.GrantedNonPersonalized);
            PublishState(personalized ? "Consent: Personalized" : "Consent: Non-Personalized");
        }

        public async UniTask<OperationResult> WatchRewardedDoubleCoinsAsync(CancellationToken ct = default)
        {
            var opId = OperationId.Compose("rv", Guid.NewGuid().ToString("N"));
            var res = await _ads.ShowQuotedRewardedAsync("rv_bonus", opId, "coins", 100, multiplierPercent: 200, extraAmount: 0, ct: ct);
            PublishState(res.Succeeded ? "Rewarded Ad +200 Coins!" : $"Rewarded Ad: {res.Status} ({res.Reason})");
            return res;
        }

        public async UniTask<OperationResult> TryInterstitialAsync(CancellationToken ct = default)
        {
            var res = await _ads.TryShowInterstitialAsync("level_end", "inter_end", ct);
            PublishState(res.Succeeded ? "Interstitial shown" : $"Interstitial suppressed: {res.Reason}");
            return res;
        }

        public async UniTask<OperationResult> BuyNoAdsPackAsync(CancellationToken ct = default)
        {
            var res = await _purchases.PurchaseAsync("no_ads_pack", ct);
            PublishState(res.Succeeded ? "Purchased No-Ads Pack (+100 Paid Gems)!" : $"IAP: {res.Status} ({res.Reason})");
            return res;
        }

        public async UniTask<OperationResult<long>> SyncCloudAsync(CancellationToken ct = default)
        {
            var payload = Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes($"score={_board.Score};merges={_board.TotalMerges}"));
            var res = _pushCloudCas != null
                ? await _pushCloudCas(payload, ct)
                : OperationResult<long>.Unavailable(ErrorCode.NotReady);
            PublishState(res.Succeeded ? $"Cloud synced v{res.Value}" : $"Cloud sync: {res.Reason}");
            return res;
        }

        public void ToggleLanguage()
        {
            var next = string.Equals(_loc.CurrentLanguage, "en", StringComparison.OrdinalIgnoreCase) ? "zh-CN" : "en";
            _loc.SetLanguage(next);
            PublishState("Language -> " + next);
        }

        private void GrantBonusCoins(string src, long amount)
        {
            var opId = OperationId.Compose(src, Guid.NewGuid().ToString("N"));
            using (var batch = _save.BeginBatch(SaveBucket.HotProgress))
            {
                if (_claims.TryReserveOnce(batch, opId))
                    _fulfillment?.PrepareGrantLocal(batch, RewardSpec.Local("coins", amount), src, opId);
                _save.Commit(batch);
            }
            PublishState($"+{amount} Coins ({src})");
        }

        private void PublishState(string status)
        {
            _status = status;
            _hudState.Value = BuildSnapshot();
        }

        private OrbitMergeHudState BuildSnapshot()
        {
            var targetScore = 100;
            if (_config != null && _config.IsLoaded)
            {
                var levels = _config.Get<LevelConfigTable>();
                if (levels != null && levels.TryGet(1, out var row))
                    targetScore = row.TargetScore;
            }

            var cellsCopy = new int[OrbitMergeBoard.CellCount];
            for (var i = 0; i < OrbitMergeBoard.CellCount; i++)
                cellsCopy[i] = _board.GetCell(i);

            var title = _loc != null ? _loc.Get(LocalizationKeys.item_coins) : "Orbit Merge";
            return new OrbitMergeHudState(
                title: "Orbit Merge — " + title,
                score: _board.Score,
                targetScore: targetScore,
                coins: _getCoins != null ? _getCoins("coins") : 0,
                paidGems: _getPaidGems != null ? _getPaidGems("gems") : 0,
                hasNoAds: _hasEntitlement != null && _hasEntitlement("no_ads"),
                consentGranted: _consent != null && _consent.AllowsThirdPartySdks,
                canUndo: _board.CanUndo,
                language: _loc?.CurrentLanguage ?? "en",
                status: _status,
                cells: cellsCopy);
        }

        public void Dispose()
        {
            _gmReg?.Dispose();
            _hudState.Dispose();
        }
    }
}

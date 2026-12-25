using System;
using System.Buffers;
using System.Collections.Generic;
using HCGF.Contracts.Economy;
using HCGF.Contracts.Modules;
using HCGF.Contracts.Save;
using HCGF.Kernel.Identity;
using HCGF.Kernel.Math;
using HCGF.Kernel.Results;
using HCGF.Kernel.Time;

[assembly: HcgfModuleAssembly]

namespace HCGF.Kit.Season
{
    public enum SeasonPhase : byte
    {
        Upcoming = 0,
        Active = 1,
        Settlement = 2,
        Ended = 3
    }

    public sealed class SeasonSaveModel : ISaveableModel
    {
        public const string Key = "hcgf.kit.season.state";
        public int ActiveSeasonId { get; private set; } = 1;
        public long SeasonPoints { get; private set; }
        public int HighestDivision { get; private set; }
        private readonly HashSet<int> _settledSeasons = new HashSet<int>();

        public string SaveKey => Key;
        public int SchemaVersion => 1;
        public SaveBucket Bucket => SaveBucket.HotProgress;

        public bool IsSettled(int seasonId) => _settledSeasons.Contains(seasonId);

        public void Update(ISaveBatch batch, int seasonId, long points, int division, int settledSeasonId = -1)
        {
            if (batch.Bucket != SaveBucket.HotProgress) throw new InvalidOperationException("HotProgress required.");
            batch.MarkDirty(this);
            ActiveSeasonId = seasonId;
            SeasonPoints = points;
            HighestDivision = division;
            if (settledSeasonId > 0) _settledSeasons.Add(settledSeasonId);
        }

        public void ResetToDefault()
        {
            ActiveSeasonId = 1;
            SeasonPoints = 0;
            HighestDivision = 0;
            _settledSeasons.Clear();
        }

        public void Serialize(IBufferWriter<byte> w)
        {
            SaveBinaryIO.WriteInt32(w, ActiveSeasonId);
            SaveBinaryIO.WriteInt64(w, SeasonPoints);
            SaveBinaryIO.WriteInt32(w, HighestDivision);
            SaveBinaryIO.WriteInt32(w, _settledSeasons.Count);
            foreach (var s in _settledSeasons) SaveBinaryIO.WriteInt32(w, s);
        }

        public void Deserialize(ReadOnlySpan<byte> p, int v)
        {
            ResetToDefault();
            var off = 0;
            if (SaveBinaryIO.TryReadInt32(p, ref off, out var sid)) ActiveSeasonId = sid;
            if (SaveBinaryIO.TryReadInt64(p, ref off, out var pts)) SeasonPoints = pts;
            if (SaveBinaryIO.TryReadInt32(p, ref off, out var div)) HighestDivision = div;
            if (SaveBinaryIO.TryReadInt32(p, ref off, out var cnt))
            {
                for (var i = 0; i < cnt; i++)
                    if (SaveBinaryIO.TryReadInt32(p, ref off, out var ss))
                        _settledSeasons.Add(ss);
            }
        }
    }

    public sealed class SeasonService
    {
        private readonly SeasonSaveModel _model;
        private readonly ISaveService _save;
        private readonly ILocalClaimLedger _claims;
        private readonly IClock _clock;
        private readonly IRewardFulfillmentPort _optionalFulfillment;

        public int ActiveSeasonId => _model.ActiveSeasonId;
        public long SeasonPoints => _model.SeasonPoints;
        public int HighestDivision => _model.HighestDivision;
        public long PointsPerDivision { get; set; } = 500;

        public SeasonService(SeasonSaveModel model, ISaveService save, ILocalClaimLedger claims, IClock clock, IRewardFulfillmentPort optionalFulfillment = null)
        {
            _model = model ?? throw new ArgumentNullException(nameof(model));
            _save = save ?? throw new ArgumentNullException(nameof(save));
            _claims = claims ?? throw new ArgumentNullException(nameof(claims));
            _clock = clock ?? throw new ArgumentNullException(nameof(clock));
            _optionalFulfillment = optionalFulfillment;
        }

        public SeasonPhase EvaluatePhase(TimeRange activeRange, long settlementWindowMs)
        {
            var now = _clock.UtcNowMilliseconds;
            if (now < activeRange.StartUtcMs) return SeasonPhase.Upcoming;
            if (activeRange.Contains(now)) return SeasonPhase.Active;
            if (now < activeRange.EndUtcMs + Math.Max(0, settlementWindowMs)) return SeasonPhase.Settlement;
            return SeasonPhase.Ended;
        }

        public OperationResult AddSeasonPoints(int seasonId, TimeRange activeRange, long delta)
        {
            if (seasonId <= 0 || seasonId < _model.ActiveSeasonId || delta <= 0)
                return OperationResult.Rejected(ErrorCode.InvalidArgument);
            if (EvaluatePhase(activeRange, 0) != SeasonPhase.Active)
                return OperationResult.Rejected(new ErrorCode("season_not_active"));

            using (var batch = _save.BeginBatch(SaveBucket.HotProgress))
            {
                var basePoints = _model.ActiveSeasonId == seasonId ? _model.SeasonPoints : 0L;
                var nextPoints = SafeMath.SaturatingAdd(basePoints, delta);
                var nextDiv = (int)Math.Min(int.MaxValue, nextPoints / Math.Max(1L, PointsPerDivision));
                var bestDiv = _model.ActiveSeasonId == seasonId ? Math.Max(_model.HighestDivision, nextDiv) : nextDiv;
                _model.Update(batch, seasonId, nextPoints, bestDiv);
                return _save.Commit(batch).ToOperationResult();
            }
        }

        public OperationResult ClaimSettlementReward(int seasonId, TimeRange activeRange, long settlementWindowMs, RewardSpec reward, OperationId opId)
        {
            if (!opId.IsValid || seasonId <= 0) return OperationResult.Rejected(ErrorCode.InvalidArgument);
            if (_claims.HasClaimed(opId) || _model.IsSettled(seasonId)) return OperationResult.Completed(opId.Value);
            var phase = EvaluatePhase(activeRange, settlementWindowMs);
            if (phase != SeasonPhase.Settlement) return OperationResult.Rejected(new ErrorCode("season_not_in_settlement"));
            if (_model.ActiveSeasonId != seasonId || _model.SeasonPoints <= 0)
                return OperationResult.Rejected(new ErrorCode("season_not_participated"));

            using (var batch = _save.BeginBatch(SaveBucket.HotProgress))
            {
                if (!_claims.TryReserveOnce(batch, opId)) return OperationResult.Completed(opId.Value);
                _model.Update(batch, _model.ActiveSeasonId, _model.SeasonPoints, _model.HighestDivision, settledSeasonId: seasonId);
                if (_optionalFulfillment != null && reward != null)
                {
                    var g = _optionalFulfillment.PrepareGrantLocal(batch, reward, "season:settle:" + seasonId, opId);
                    if (!g.Succeeded) return g;
                }
                return _save.Commit(batch).ToOperationResult(opId.Value);
            }
        }
    }

    [HcgfModule(Id = "hcgf.kit.season", DisplayName = "HCGF Season Kit", Order = 166, Platforms = HcgfPlatforms.All)]
    [HcgfModuleCategory(ModuleCategory.LiveOps)]
    [HcgfModuleSave(SeasonSaveModel.Key, 1)]
    [HcgfRequiresCapability(typeof(ISaveService))]
    [HcgfRequiresCapability(typeof(ILocalClaimLedger))]
    [HcgfRequiresCapability(typeof(IClock))]
    [HcgfOptionalCapability(typeof(IRewardFulfillmentPort))]
    [HcgfProvidesCapability(typeof(SeasonService))]
    internal sealed class SeasonKitInstaller : IHcgfModuleInstaller
    {
        public void Install(IServiceRegistrar registrar, IModuleInstallContext context)
        {
            registrar.RegisterSingletonAsSelfAnd<SeasonSaveModel, ISaveableModel>();
            registrar.RegisterFactory<SeasonService>(r =>
            {
                r.TryResolve<IRewardFulfillmentPort>(out var fulfill);
                return new SeasonService(r.Resolve<SeasonSaveModel>(), r.Resolve<ISaveService>(), r.Resolve<ILocalClaimLedger>(), r.Resolve<IClock>(), fulfill);
            });
        }
    }
}

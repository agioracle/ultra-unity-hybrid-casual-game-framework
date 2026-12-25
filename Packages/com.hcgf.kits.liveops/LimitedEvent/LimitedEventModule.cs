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

namespace HCGF.Kit.LimitedEvent
{
    public enum EventPhase : byte
    {
        Upcoming = 0,
        Active = 1,
        GraceClaim = 2,
        Ended = 3
    }

    public sealed class LimitedEventSaveModel : ISaveableModel
    {
        public const string Key = "hcgf.kit.limited_event.state";
        private readonly Dictionary<string, long> _scores = new Dictionary<string, long>(StringComparer.Ordinal);
        private readonly HashSet<string> _claimedMilestones = new HashSet<string>(StringComparer.Ordinal);

        public string SaveKey => Key;
        public int SchemaVersion => 2;
        public SaveBucket Bucket => SaveBucket.HotProgress;

        public long GetScore(string eventId) => !string.IsNullOrWhiteSpace(eventId) && _scores.TryGetValue(eventId, out var s) ? s : 0L;
        public bool HasClaimedMilestone(string milestoneKey) => !string.IsNullOrWhiteSpace(milestoneKey) && _claimedMilestones.Contains(milestoneKey);

        public void AddScore(ISaveBatch batch, string eventId, long delta)
        {
            if (batch.Bucket != SaveBucket.HotProgress) throw new InvalidOperationException("HotProgress required.");
            batch.MarkDirty(this);
            _scores[eventId] = SafeMath.SaturatingAdd(GetScore(eventId), delta);
        }

        public void MarkMilestoneClaimed(ISaveBatch batch, string milestoneKey)
        {
            if (batch.Bucket != SaveBucket.HotProgress) throw new InvalidOperationException("HotProgress required.");
            if (_claimedMilestones.Contains(milestoneKey)) return;
            batch.MarkDirty(this);
            _claimedMilestones.Add(milestoneKey);
        }

        public void ResetToDefault()
        {
            _scores.Clear();
            _claimedMilestones.Clear();
        }

        public void Serialize(IBufferWriter<byte> w)
        {
            SaveBinaryIO.WriteInt32(w, _scores.Count);
            foreach (var kv in _scores) { SaveBinaryIO.WriteString(w, kv.Key); SaveBinaryIO.WriteInt64(w, kv.Value); }
            SaveBinaryIO.WriteInt32(w, _claimedMilestones.Count);
            foreach (var m in _claimedMilestones) SaveBinaryIO.WriteString(w, m);
        }

        public void Deserialize(ReadOnlySpan<byte> p, int v)
        {
            ResetToDefault();
            var off = 0;
            if (!SaveBinaryIO.TryReadInt32(p, ref off, out var c)) return;
            for (var i = 0; i < c; i++)
                if (SaveBinaryIO.TryReadString(p, ref off, out var k) && SaveBinaryIO.TryReadInt64(p, ref off, out var s))
                    _scores[k] = s;
            if (v >= 2 && SaveBinaryIO.TryReadInt32(p, ref off, out var mc))
            {
                for (var i = 0; i < mc; i++)
                    if (SaveBinaryIO.TryReadString(p, ref off, out var mk))
                        _claimedMilestones.Add(mk);
            }
        }
    }

    public sealed class LimitedEventV1ToV2Migrator : ISaveMigrator
    {
        public string SaveKey => LimitedEventSaveModel.Key;
        public int FromVersion => 1;
        public int ToVersion => 2;

        public byte[] Migrate(ReadOnlySpan<byte> oldPayload)
        {
            var tmp = new LimitedEventSaveModel();
            tmp.Deserialize(oldPayload, 1);
            var w = new SaveByteBufferWriter(Math.Max(64, oldPayload.Length * 2));
            tmp.Serialize(w);
            return w.ToArray();
        }
    }

    public sealed class LimitedEventService
    {
        private readonly LimitedEventSaveModel _model;
        private readonly ISaveService _save;
        private readonly ILocalClaimLedger _claims;
        private readonly IClock _clock;
        private readonly IRewardFulfillmentPort _optionalFulfillment;

        public LimitedEventService(LimitedEventSaveModel model, ISaveService save, ILocalClaimLedger claims, IClock clock, IRewardFulfillmentPort optionalFulfillment = null)
        {
            _model = model; _save = save; _claims = claims; _clock = clock; _optionalFulfillment = optionalFulfillment;
        }

        public long GetScore(string eventId) => _model.GetScore(eventId);
        public bool HasClaimedMilestone(string eventId, long requiredScore)
            => _model.HasClaimedMilestone(MilestoneKey(eventId, requiredScore));

        public EventPhase EvaluatePhase(TimeRange activeRange, long graceDurationMs)
        {
            var now = _clock.UtcNowMilliseconds;
            if (now < activeRange.StartUtcMs) return EventPhase.Upcoming;
            if (activeRange.Contains(now)) return EventPhase.Active;
            if (now < activeRange.EndUtcMs + Math.Max(0, graceDurationMs)) return EventPhase.GraceClaim;
            return EventPhase.Ended;
        }

        public OperationResult RecordScore(string eventId, TimeRange activeRange, long delta)
        {
            if (string.IsNullOrWhiteSpace(eventId) || delta <= 0)
                return OperationResult.Rejected(ErrorCode.InvalidArgument);
            if (EvaluatePhase(activeRange, 0) != EventPhase.Active)
                return OperationResult.Rejected(new ErrorCode("event_not_active"));
            using (var batch = _save.BeginBatch(SaveBucket.HotProgress))
            {
                _model.AddScore(batch, eventId, delta);
                return _save.Commit(batch).ToOperationResult(eventId);
            }
        }

        public OperationResult ClaimMilestone(string eventId, TimeRange activeRange, long graceMs, long requiredScore, RewardSpec reward, OperationId opId)
        {
            if (string.IsNullOrWhiteSpace(eventId) || !opId.IsValid)
                return OperationResult.Rejected(ErrorCode.InvalidArgument);
            if (_claims.HasClaimed(opId)) return OperationResult.Completed(opId.Value);
            var phase = EvaluatePhase(activeRange, graceMs);
            if (phase != EventPhase.Active && phase != EventPhase.GraceClaim)
                return OperationResult.Rejected(new ErrorCode("event_closed"));
            if (_model.GetScore(eventId) < requiredScore)
                return OperationResult.Rejected(new ErrorCode("score_insufficient"));

            var mKey = MilestoneKey(eventId, requiredScore);
            if (_model.HasClaimedMilestone(mKey))
                return OperationResult.Completed(opId.Value);

            using (var batch = _save.BeginBatch(SaveBucket.HotProgress))
            {
                if (!_claims.TryReserveOnce(batch, opId)) return OperationResult.Completed(opId.Value);
                _model.MarkMilestoneClaimed(batch, mKey);
                if (_optionalFulfillment != null && reward != null)
                {
                    var g = _optionalFulfillment.PrepareGrantLocal(batch, reward, "event:" + mKey, opId);
                    if (!g.Succeeded) return g;
                }
                return _save.Commit(batch).ToOperationResult(opId.Value);
            }
        }

        private static string MilestoneKey(string eventId, long requiredScore) => eventId + ":" + requiredScore;
    }

    [HcgfModule(Id = "hcgf.kit.limited_event", DisplayName = "HCGF Limited Event Kit", Order = 165, Platforms = HcgfPlatforms.All)]
    [HcgfModuleCategory(ModuleCategory.LiveOps)]
    [HcgfModuleSave(LimitedEventSaveModel.Key, 2)]
    [HcgfRequiresCapability(typeof(ISaveService))]
    [HcgfRequiresCapability(typeof(ILocalClaimLedger))]
    [HcgfRequiresCapability(typeof(IClock))]
    [HcgfOptionalCapability(typeof(IRewardFulfillmentPort))]
    [HcgfProvidesCapability(typeof(LimitedEventService))]
    internal sealed class LimitedEventKitInstaller : IHcgfModuleInstaller
    {
        public void Install(IServiceRegistrar registrar, IModuleInstallContext context)
        {
            registrar.RegisterSingletonAsSelfAnd<LimitedEventSaveModel, ISaveableModel>();
            registrar.RegisterSingleton<LimitedEventV1ToV2Migrator, ISaveMigrator>();
            registrar.RegisterFactory<LimitedEventService>(r =>
            {
                r.TryResolve<IRewardFulfillmentPort>(out var fulfill);
                return new LimitedEventService(r.Resolve<LimitedEventSaveModel>(), r.Resolve<ISaveService>(), r.Resolve<ILocalClaimLedger>(), r.Resolve<IClock>(), fulfill);
            });
        }
    }
}

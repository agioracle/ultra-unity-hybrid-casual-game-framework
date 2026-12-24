using System;
using System.Buffers;
using System.Collections.Generic;
using HCGF.Contracts.Economy;
using HCGF.Contracts.Modules;
using HCGF.Contracts.Save;
using HCGF.Kernel.Identity;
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

        public string SaveKey => Key;
        public int SchemaVersion => 1;
        public SaveBucket Bucket => SaveBucket.HotProgress;

        public long GetScore(string eventId) => _scores.TryGetValue(eventId, out var s) ? s : 0L;
        public void AddScore(ISaveBatch batch, string eventId, long delta)
        {
            if (batch.Bucket != SaveBucket.HotProgress) throw new InvalidOperationException("HotProgress required.");
            _scores[eventId] = GetScore(eventId) + delta;
            batch.MarkDirty(this);
        }

        public void ResetToDefault() => _scores.Clear();
        public void Serialize(IBufferWriter<byte> w)
        {
            SaveBinaryIO.WriteInt32(w, _scores.Count);
            foreach (var kv in _scores) { SaveBinaryIO.WriteString(w, kv.Key); SaveBinaryIO.WriteInt64(w, kv.Value); }
        }
        public void Deserialize(ReadOnlySpan<byte> p, int v)
        {
            ResetToDefault();
            var off = 0;
            if (!SaveBinaryIO.TryReadInt32(p, ref off, out var c)) return;
            for (var i = 0; i < c; i++)
                if (SaveBinaryIO.TryReadString(p, ref off, out var k) && SaveBinaryIO.TryReadInt64(p, ref off, out var s))
                    _scores[k] = s;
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
            if (EvaluatePhase(activeRange, 0) != EventPhase.Active || delta <= 0)
                return OperationResult.Rejected(new ErrorCode("event_not_active"));
            using (var batch = _save.BeginBatch(SaveBucket.HotProgress))
            {
                _model.AddScore(batch, eventId, delta);
                return _save.Commit(batch).ToOperationResult(eventId);
            }
        }

        public OperationResult ClaimMilestone(string eventId, TimeRange activeRange, long graceMs, long requiredScore, RewardSpec reward, OperationId opId)
        {
            var phase = EvaluatePhase(activeRange, graceMs);
            if (phase != EventPhase.Active && phase != EventPhase.GraceClaim)
                return OperationResult.Rejected(new ErrorCode("event_closed"));
            if (_model.GetScore(eventId) < requiredScore)
                return OperationResult.Rejected(new ErrorCode("score_insufficient"));

            using (var batch = _save.BeginBatch(SaveBucket.HotProgress))
            {
                if (!_claims.TryReserveOnce(batch, opId)) return OperationResult.Completed(opId.Value);
                if (_optionalFulfillment != null && reward != null)
                {
                    var g = _optionalFulfillment.PrepareGrantLocal(batch, reward, "event:" + eventId, opId);
                    if (!g.Succeeded) return g;
                }
                return _save.Commit(batch).ToOperationResult(opId.Value);
            }
        }
    }

    [HcgfModule(Id = "hcgf.kit.limited_event", DisplayName = "HCGF Limited Event Kit", Order = 165, Platforms = HcgfPlatforms.All)]
    [HcgfModuleCategory(ModuleCategory.LiveOps)]
    [HcgfModuleSave(LimitedEventSaveModel.Key, 1)]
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
            registrar.RegisterFactory<LimitedEventService>(r =>
            {
                r.TryResolve<IRewardFulfillmentPort>(out var fulfill);
                return new LimitedEventService(r.Resolve<LimitedEventSaveModel>(), r.Resolve<ISaveService>(), r.Resolve<ILocalClaimLedger>(), r.Resolve<IClock>(), fulfill);
            });
        }
    }
}

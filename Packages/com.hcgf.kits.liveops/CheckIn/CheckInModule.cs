using System;
using System.Buffers;
using HCGF.Contracts.Economy;
using HCGF.Contracts.Modules;
using HCGF.Contracts.Save;
using HCGF.Kernel.Identity;
using HCGF.Kernel.Results;
using HCGF.Kernel.Time;

[assembly: HcgfModuleAssembly]

namespace HCGF.Kit.CheckIn
{
    public sealed class CheckInSaveModel : ISaveableModel
    {
        public const string Key = "hcgf.kit.checkin.state";
        public int ClaimedDays { get; private set; }
        public long LastClaimDayIndex { get; private set; } = -1;
        public long ClaimedDayMask { get; private set; }
        public long CycleStartDayIndex { get; private set; } = -1;

        public string SaveKey => Key;
        public int SchemaVersion => 2;
        public SaveBucket Bucket => SaveBucket.HotProgress;

        public bool IsDayClaimed(int dayNumber)
            => dayNumber >= 1 && dayNumber <= 62 && (ClaimedDayMask & (1L << (dayNumber - 1))) != 0;

        public void RecordClaim(ISaveBatch batch, int nextDays, long dayIndex, bool resetMask = false)
        {
            if (batch.Bucket != SaveBucket.HotProgress) throw new InvalidOperationException("HotProgress required.");
            batch.MarkDirty(this);
            if (resetMask || CycleStartDayIndex < 0)
            {
                ClaimedDayMask = 0L;
                CycleStartDayIndex = dayIndex;
            }
            ClaimedDays = nextDays;
            LastClaimDayIndex = dayIndex;
            if (nextDays >= 1 && nextDays <= 62)
                ClaimedDayMask |= 1L << (nextDays - 1);
        }

        public void RecordMakeUp(ISaveBatch batch, int dayNumber)
        {
            if (batch.Bucket != SaveBucket.HotProgress) throw new InvalidOperationException("HotProgress required.");
            batch.MarkDirty(this);
            if (dayNumber >= 1 && dayNumber <= 62)
            {
                ClaimedDayMask |= 1L << (dayNumber - 1);
                if (dayNumber > ClaimedDays) ClaimedDays = dayNumber;
            }
        }

        public void ResetToDefault() { ClaimedDays = 0; LastClaimDayIndex = -1; ClaimedDayMask = 0L; CycleStartDayIndex = -1; }

        public void Serialize(IBufferWriter<byte> w)
        {
            SaveBinaryIO.WriteInt32(w, ClaimedDays);
            SaveBinaryIO.WriteInt64(w, LastClaimDayIndex);
            SaveBinaryIO.WriteInt64(w, ClaimedDayMask);
            SaveBinaryIO.WriteInt64(w, CycleStartDayIndex);
        }

        public void Deserialize(ReadOnlySpan<byte> p, int v)
        {
            ResetToDefault();
            var off = 0;
            if (SaveBinaryIO.TryReadInt32(p, ref off, out var d)) ClaimedDays = d;
            if (SaveBinaryIO.TryReadInt64(p, ref off, out var i)) LastClaimDayIndex = i;
            if (v >= 2 && SaveBinaryIO.TryReadInt64(p, ref off, out var m)) ClaimedDayMask = m;
            else if (ClaimedDays > 0 && ClaimedDays <= 62) ClaimedDayMask = (1L << ClaimedDays) - 1L;
            if (v >= 2 && off < p.Length && SaveBinaryIO.TryReadInt64(p, ref off, out var csd))
                CycleStartDayIndex = csd;
            else if (LastClaimDayIndex >= 0 && ClaimedDays > 0)
                CycleStartDayIndex = LastClaimDayIndex - (ClaimedDays - 1);
        }
    }

    public sealed class CheckInV1ToV2Migrator : ISaveMigrator
    {
        public string SaveKey => CheckInSaveModel.Key;
        public int FromVersion => 1;
        public int ToVersion => 2;

        public byte[] Migrate(ReadOnlySpan<byte> oldPayload)
        {
            var tmp = new CheckInSaveModel();
            tmp.Deserialize(oldPayload, 1);
            var w = new SaveByteBufferWriter(32);
            tmp.Serialize(w);
            return w.ToArray();
        }
    }

    public sealed class CheckInService
    {
        private readonly CheckInSaveModel _model;
        private readonly ISaveService _save;
        private readonly ILocalClaimLedger _claims;
        private readonly IClock _clock;
        private readonly IRewardFulfillmentPort _optionalFulfillment;

        public int CycleLength { get; set; } = 7;
        public int ClaimedDays => _model.ClaimedDays;
        public bool IsDayClaimed(int dayNumber) => _model.IsDayClaimed(dayNumber);

        public CheckInService(CheckInSaveModel model, ISaveService save, ILocalClaimLedger claims, IClock clock, IRewardFulfillmentPort optionalFulfillment = null)
        {
            _model = model ?? throw new ArgumentNullException(nameof(model));
            _save = save ?? throw new ArgumentNullException(nameof(save));
            _claims = claims ?? throw new ArgumentNullException(nameof(claims));
            _clock = clock ?? throw new ArgumentNullException(nameof(clock));
            _optionalFulfillment = optionalFulfillment;
        }

        public bool CanClaimToday() => (_clock.UtcNowMilliseconds / 86_400_000L) > _model.LastClaimDayIndex;

        public OperationResult ClaimToday(RewardSpec reward, OperationId opId)
        {
            if (!opId.IsValid) return OperationResult.Rejected(ErrorCode.InvalidArgument);
            if (_claims.HasClaimed(opId)) return OperationResult.Completed(opId.Value);
            if (!CanClaimToday()) return OperationResult.Rejected(new ErrorCode("already_claimed_today"));
            var today = _clock.UtcNowMilliseconds / 86_400_000L;

            using (var batch = _save.BeginBatch(SaveBucket.HotProgress))
            {
                if (!_claims.TryReserveOnce(batch, opId))
                    return OperationResult.Completed(opId.Value);

                var cycle = Math.Max(1, Math.Min(62, CycleLength));
                var resetMask = _model.ClaimedDays >= cycle;
                var nextDay = (_model.ClaimedDays % cycle) + 1;
                _model.RecordClaim(batch, nextDay, today, resetMask);
                if (_optionalFulfillment != null && reward != null)
                {
                    var g = _optionalFulfillment.PrepareGrantLocal(batch, reward, "checkin:day_" + nextDay, opId);
                    if (!g.Succeeded) return g;
                }
                return _save.Commit(batch).ToOperationResult(opId.Value);
            }
        }

        /// <summary>Retroactive make-up check-in (补签) strictly limited to past missed days in the current cycle.</summary>
        public OperationResult ClaimMakeUpDay(int dayNumber, RewardSpec reward, OperationId opId)
        {
            var cycle = Math.Max(1, Math.Min(62, CycleLength));
            if (!opId.IsValid || dayNumber < 1 || dayNumber > cycle)
                return OperationResult.Rejected(ErrorCode.InvalidArgument);
            if (_claims.HasClaimed(opId) || _model.IsDayClaimed(dayNumber))
                return OperationResult.Completed(opId.Value);

            var today = _clock.UtcNowMilliseconds / 86_400_000L;
            if (_model.CycleStartDayIndex < 0)
                return OperationResult.Rejected(new ErrorCode("makeup_day_not_eligible"));
            var elapsedDayInCycle = (int)Math.Min(cycle, Math.Max(0L, (today - _model.CycleStartDayIndex) + 1L));
            // Only strictly past missed days (< elapsedDayInCycle, or < ClaimedDays) may be made up — never future days!
            var maxEligibleMakeUpDay = Math.Max(elapsedDayInCycle - 1, _model.ClaimedDays - 1);
            if (dayNumber > maxEligibleMakeUpDay)
                return OperationResult.Rejected(new ErrorCode("makeup_future_day_forbidden"));

            using (var batch = _save.BeginBatch(SaveBucket.HotProgress))
            {
                if (!_claims.TryReserveOnce(batch, opId))
                    return OperationResult.Completed(opId.Value);

                _model.RecordMakeUp(batch, dayNumber);
                if (_optionalFulfillment != null && reward != null)
                {
                    var g = _optionalFulfillment.PrepareGrantLocal(batch, reward, "checkin:makeup_day_" + dayNumber, opId);
                    if (!g.Succeeded) return g;
                }
                return _save.Commit(batch).ToOperationResult(opId.Value);
            }
        }
    }

    [HcgfModule(Id = "hcgf.kit.checkin", DisplayName = "HCGF Check-In Kit", Order = 150, Platforms = HcgfPlatforms.All)]
    [HcgfModuleCategory(ModuleCategory.LiveOps)]
    [HcgfModuleSave(CheckInSaveModel.Key, 2)]
    [HcgfRequiresCapability(typeof(ISaveService))]
    [HcgfRequiresCapability(typeof(ILocalClaimLedger))]
    [HcgfRequiresCapability(typeof(IClock))]
    [HcgfOptionalCapability(typeof(IRewardFulfillmentPort))]
    [HcgfProvidesCapability(typeof(CheckInService))]
    internal sealed class CheckInKitInstaller : IHcgfModuleInstaller
    {
        public void Install(IServiceRegistrar registrar, IModuleInstallContext context)
        {
            registrar.RegisterSingletonAsSelfAnd<CheckInSaveModel, ISaveableModel>();
            registrar.RegisterSingleton<CheckInV1ToV2Migrator, ISaveMigrator>();
            registrar.RegisterFactory<CheckInService>(r =>
            {
                r.TryResolve<IRewardFulfillmentPort>(out var fulfill);
                return new CheckInService(r.Resolve<CheckInSaveModel>(), r.Resolve<ISaveService>(), r.Resolve<ILocalClaimLedger>(), r.Resolve<IClock>(), fulfill);
            });
        }
    }
}

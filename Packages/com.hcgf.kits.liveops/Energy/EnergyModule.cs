using System;
using System.Buffers;
using HCGF.Contracts.Modules;
using HCGF.Contracts.Save;
using HCGF.Kernel.Identity;
using HCGF.Kernel.Results;
using HCGF.Kernel.Time;

[assembly: HcgfModuleAssembly]

namespace HCGF.Kit.Energy
{
    public sealed class EnergySaveModel : ISaveableModel
    {
        public const string Key = "hcgf.kit.energy.state";
        public int Current { get; private set; } = 5;
        public int Max { get; private set; } = 5;
        public long LastRegenUtcMs { get; private set; }
        public long UnlimitedUntilUtcMs { get; private set; }

        public string SaveKey => Key;
        public int SchemaVersion => 1;
        public SaveBucket Bucket => SaveBucket.HotProgress;

        public void Set(ISaveBatch batch, int current, int max, long lastRegenUtcMs, long unlimitedUntilUtcMs)
        {
            if (batch.Bucket != SaveBucket.HotProgress) throw new InvalidOperationException("HotProgress required.");
            Current = current < 0 ? 0 : current;
            Max = max < 1 ? 1 : max;
            LastRegenUtcMs = lastRegenUtcMs;
            UnlimitedUntilUtcMs = unlimitedUntilUtcMs;
            batch.MarkDirty(this);
        }

        public void ResetToDefault() { Current = 5; Max = 5; LastRegenUtcMs = 0; UnlimitedUntilUtcMs = 0; }

        public void Serialize(IBufferWriter<byte> w)
        {
            SaveBinaryIO.WriteInt32(w, Current);
            SaveBinaryIO.WriteInt32(w, Max);
            SaveBinaryIO.WriteInt64(w, LastRegenUtcMs);
            SaveBinaryIO.WriteInt64(w, UnlimitedUntilUtcMs);
        }

        public void Deserialize(ReadOnlySpan<byte> p, int v)
        {
            ResetToDefault();
            var off = 0;
            if (SaveBinaryIO.TryReadInt32(p, ref off, out var c)) Current = c;
            if (SaveBinaryIO.TryReadInt32(p, ref off, out var m)) Max = Math.Max(1, m);
            if (SaveBinaryIO.TryReadInt64(p, ref off, out var r)) LastRegenUtcMs = r;
            if (SaveBinaryIO.TryReadInt64(p, ref off, out var u)) UnlimitedUntilUtcMs = u;
        }
    }

    /// <summary>
    /// Standalone stamina / energy kit with offline regeneration, spend-from-full anchor reset,
    /// overfill refill, and unlimited-energy buff windows. Zero compile dependency on Economy kit.
    /// </summary>
    public sealed class EnergyService
    {
        private readonly EnergySaveModel _model;
        private readonly ISaveService _save;
        private readonly IClock _clock;

        public long RegenIntervalMs { get; set; } = 15 * 60 * 1000L; // 15 min per unit

        public EnergyService(EnergySaveModel model, ISaveService save, IClock clock)
        {
            _model = model ?? throw new ArgumentNullException(nameof(model));
            _save = save ?? throw new ArgumentNullException(nameof(save));
            _clock = clock ?? throw new ArgumentNullException(nameof(clock));
        }

        public bool IsUnlimitedActive => _clock.UtcNowMilliseconds < _model.UnlimitedUntilUtcMs;
        public int MaxEnergy => _model.Max;

        public int GetCurrentEnergy()
        {
            var (cur, _) = ComputeRegenerated(_clock.UtcNowMilliseconds);
            return cur;
        }

        public long GetMillisUntilNextRegen()
        {
            var now = _clock.UtcNowMilliseconds;
            var (cur, anchor) = ComputeRegenerated(now);
            if (cur >= _model.Max || RegenIntervalMs <= 0) return 0L;
            var elapsed = Math.Max(0L, now - anchor);
            return Math.Max(0L, RegenIntervalMs - (elapsed % RegenIntervalMs));
        }

        public OperationResult ConfigureCapacity(int maxEnergy, int initialEnergy = -1)
        {
            if (maxEnergy < 1) return OperationResult.Rejected(ErrorCode.InvalidArgument);
            var now = _clock.UtcNowMilliseconds;
            using (var batch = _save.BeginBatch(SaveBucket.HotProgress))
            {
                var cur = initialEnergy >= 0 ? initialEnergy : _model.Current;
                _model.Set(batch, cur, maxEnergy, now, _model.UnlimitedUntilUtcMs);
                return _save.Commit(batch).ToOperationResult();
            }
        }

        public OperationResult TrySpend(int amount = 1)
        {
            if (amount <= 0) return OperationResult.Rejected(ErrorCode.InvalidArgument);
            var now = _clock.UtcNowMilliseconds;
            if (now < _model.UnlimitedUntilUtcMs) return OperationResult.Completed("unlimited_energy");

            var (cur, anchor) = ComputeRegenerated(now);
            if (cur < amount) return OperationResult.Rejected(new ErrorCode("insufficient_energy"));

            var next = cur - amount;
            // Reset regen anchor to NOW when dropping below Max from full/overfull so timer starts cleanly!
            var nextAnchor = (cur >= _model.Max && next < _model.Max) ? now : anchor;
            using (var batch = _save.BeginBatch(SaveBucket.HotProgress))
            {
                _model.Set(batch, next, _model.Max, nextAnchor, _model.UnlimitedUntilUtcMs);
                return _save.Commit(batch).ToOperationResult();
            }
        }

        public OperationResult Refill(int amount, bool allowOverfill = true)
        {
            if (amount <= 0) return OperationResult.Rejected(ErrorCode.InvalidArgument);
            var now = _clock.UtcNowMilliseconds;
            var (cur, anchor) = ComputeRegenerated(now);
            var next = allowOverfill ? cur + amount : Math.Min(_model.Max, cur + amount);
            var nextAnchor = next >= _model.Max ? now : anchor;
            using (var batch = _save.BeginBatch(SaveBucket.HotProgress))
            {
                _model.Set(batch, next, _model.Max, nextAnchor, _model.UnlimitedUntilUtcMs);
                return _save.Commit(batch).ToOperationResult();
            }
        }

        public OperationResult GrantUnlimited(long durationMs)
        {
            if (durationMs <= 0) return OperationResult.Rejected(ErrorCode.InvalidArgument);
            var now = _clock.UtcNowMilliseconds;
            var baseTime = Math.Max(now, _model.UnlimitedUntilUtcMs);
            using (var batch = _save.BeginBatch(SaveBucket.HotProgress))
            {
                _model.Set(batch, _model.Current, _model.Max, _model.LastRegenUtcMs, baseTime + durationMs);
                return _save.Commit(batch).ToOperationResult();
            }
        }

        private (int Current, long AnchorMs) ComputeRegenerated(long nowMs)
        {
            var cur = _model.Current;
            var anchor = _model.LastRegenUtcMs <= 0 ? nowMs : _model.LastRegenUtcMs;
            if (cur >= _model.Max || RegenIntervalMs <= 0 || nowMs <= anchor)
                return (cur, anchor);

            var ticks = (nowMs - anchor) / RegenIntervalMs;
            if (ticks <= 0) return (cur, anchor);

            var added = (int)Math.Min(ticks, _model.Max - cur);
            var next = cur + added;
            var nextAnchor = next >= _model.Max ? nowMs : anchor + (added * RegenIntervalMs);
            return (next, nextAnchor);
        }
    }

    [HcgfModule(Id = "hcgf.kit.energy", DisplayName = "HCGF Energy Kit", Order = 169, Platforms = HcgfPlatforms.All)]
    [HcgfModuleCategory(ModuleCategory.LiveOps)]
    [HcgfModuleSave(EnergySaveModel.Key, 1)]
    [HcgfRequiresCapability(typeof(ISaveService))]
    [HcgfRequiresCapability(typeof(IClock))]
    [HcgfProvidesCapability(typeof(EnergyService))]
    internal sealed class EnergyKitInstaller : IHcgfModuleInstaller
    {
        public void Install(IServiceRegistrar registrar, IModuleInstallContext context)
        {
            registrar.RegisterSingletonAsSelfAnd<EnergySaveModel, ISaveableModel>();
            registrar.RegisterFactory<EnergyService>(r =>
                new EnergyService(r.Resolve<EnergySaveModel>(), r.Resolve<ISaveService>(), r.Resolve<IClock>()));
        }
    }
}

using System;
using System.Buffers;
using Game.Core.Rules;
using HCGF.Contracts.Analytics;
using HCGF.Contracts.Save;
using HCGF.Kernel.Identity;
using HCGF.Kernel.Math;
using HCGF.Kernel.Results;

namespace Game.Features.Starter
{
    [HCGF.Contracts.Modules.Preserve]
    public sealed class StarterProgressModel : ISaveableModel
    {
        public const string Key = "game.starter.progress";

        public string SaveKey => Key;
        public int SchemaVersion => 1;
        public SaveBucket Bucket => SaveBucket.HotProgress;

        public int CurrentLevel { get; private set; } = 1;
        public long Coins { get; private set; }

        public void ApplyClear(ISaveBatch batch, int nextLevel, long rewardCoins)
        {
            if (batch.Bucket != SaveBucket.HotProgress)
                throw new InvalidOperationException("StarterProgressModel must mutate inside HotProgress.");
            CurrentLevel = nextLevel;
            Coins = SafeMath.SaturatingAdd(Coins, rewardCoins);
            batch.MarkDirty(this);
        }

        public void ResetToDefault()
        {
            CurrentLevel = 1;
            Coins = 0;
        }

        public void Serialize(IBufferWriter<byte> writer)
        {
            SaveBinaryIO.WriteInt32(writer, CurrentLevel);
            SaveBinaryIO.WriteInt64(writer, Coins);
        }

        public void Deserialize(ReadOnlySpan<byte> payload, int schemaVersion)
        {
            ResetToDefault();
            var off = 0;
            if (SaveBinaryIO.TryReadInt32(payload, ref off, out var lv) && lv >= 1)
                CurrentLevel = lv;
            if (SaveBinaryIO.TryReadInt64(payload, ref off, out var c) && c >= 0)
                Coins = c;
        }
    }

    /// <summary>
    /// L1/L2 feature use case referencing ONLY Game.Core and HCGF.Contracts (zero Runtime/VContainer/SDK imports).
    /// Demonstrates atomic HotProgress commit + idempotent OperationId dedup + OperationTracer correlation.
    /// </summary>
    public sealed class StarterSessionUseCase
    {
        private readonly StarterSessionRules _rules;
        private readonly ISaveService _save;
        private readonly ILocalClaimLedger _claims;
        private readonly StarterProgressModel _progress;
        private readonly IOperationTracer _tracer;

        public int CurrentLevel => _progress.CurrentLevel;
        public long Coins => _progress.Coins;

        [HCGF.Contracts.Modules.Preserve]
        public StarterSessionUseCase(
            StarterSessionRules rules,
            ISaveService save,
            ILocalClaimLedger claims,
            StarterProgressModel progress,
            IOperationTracer tracer)
        {
            _rules = rules ?? throw new ArgumentNullException(nameof(rules));
            _save = save ?? throw new ArgumentNullException(nameof(save));
            _claims = claims ?? throw new ArgumentNullException(nameof(claims));
            _progress = progress ?? throw new ArgumentNullException(nameof(progress));
            _tracer = tracer ?? throw new ArgumentNullException(nameof(tracer));
        }

        public OperationResult CompleteCurrentLevel(OperationId operationId)
        {
            if (!operationId.IsValid)
                return OperationResult.Rejected(ErrorCode.InvalidArgument);

            if (_claims.HasClaimed(operationId))
                return OperationResult.Completed(operationId.Value);

            var outcome = _rules.EvaluateLevelClear(_progress.CurrentLevel);
            using var batch = _save.BeginBatch(SaveBucket.HotProgress);
            if (!_claims.TryReserveOnce(batch, operationId))
                return OperationResult.Completed(operationId.Value);

            _progress.ApplyClear(batch, outcome.NextLevel, outcome.RewardCoins);
            var commit = _save.Commit(batch);
            _tracer.Record(operationId, "level_clear_committed", $"lv={outcome.NextLevel},+{outcome.RewardCoins}");
            return commit.ToOperationResult(operationId.Value);
        }
    }
}

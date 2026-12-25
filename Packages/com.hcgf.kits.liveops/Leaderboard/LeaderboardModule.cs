using System;
using System.Buffers;
using System.Collections.Generic;
using HCGF.Contracts.Economy;
using HCGF.Contracts.Modules;
using HCGF.Contracts.Save;
using HCGF.Kernel.Identity;
using HCGF.Kernel.Math;
using HCGF.Kernel.Results;

[assembly: HcgfModuleAssembly]

namespace HCGF.Kit.Leaderboard
{
    public enum ScoreAggregationMode : byte
    {
        BestOnly = 0,
        Cumulative = 1
    }

    public readonly struct LeaderboardEntry
    {
        public string PlayerId { get; }
        public long Score { get; }
        public int Rank { get; }

        public LeaderboardEntry(string playerId, long score, int rank)
        {
            PlayerId = playerId ?? string.Empty;
            Score = score;
            Rank = rank;
        }
    }

    public sealed class LeaderboardSaveModel : ISaveableModel
    {
        public const string Key = "hcgf.kit.leaderboard.state";
        private readonly Dictionary<string, Dictionary<string, long>> _boards =
            new Dictionary<string, Dictionary<string, long>>(StringComparer.Ordinal);
        private readonly HashSet<string> _claimedRewards = new HashSet<string>(StringComparer.Ordinal);

        public string SaveKey => Key;
        public int SchemaVersion => 1;
        public SaveBucket Bucket => SaveBucket.HotProgress;

        public long GetScore(string boardId, string playerId)
            => !string.IsNullOrWhiteSpace(boardId) && !string.IsNullOrWhiteSpace(playerId) &&
               _boards.TryGetValue(boardId, out var b) && b.TryGetValue(playerId, out var s) ? s : 0L;

        public IReadOnlyDictionary<string, long> GetBoardOrNull(string boardId)
            => !string.IsNullOrWhiteSpace(boardId) && _boards.TryGetValue(boardId, out var b) ? b : null;

        public bool HasClaimedReward(string rewardKey) => !string.IsNullOrWhiteSpace(rewardKey) && _claimedRewards.Contains(rewardKey);

        public void SetScore(ISaveBatch batch, string boardId, string playerId, long score)
        {
            if (batch.Bucket != SaveBucket.HotProgress) throw new InvalidOperationException("HotProgress required.");
            batch.MarkDirty(this);
            if (!_boards.TryGetValue(boardId, out var b))
                _boards[boardId] = b = new Dictionary<string, long>(StringComparer.Ordinal);
            b[playerId] = score;
        }

        public void MarkRewardClaimed(ISaveBatch batch, string rewardKey)
        {
            if (batch.Bucket != SaveBucket.HotProgress) throw new InvalidOperationException("HotProgress required.");
            if (_claimedRewards.Contains(rewardKey)) return;
            batch.MarkDirty(this);
            _claimedRewards.Add(rewardKey);
        }

        public void ResetToDefault()
        {
            _boards.Clear();
            _claimedRewards.Clear();
        }

        public void Serialize(IBufferWriter<byte> w)
        {
            SaveBinaryIO.WriteInt32(w, _boards.Count);
            foreach (var b in _boards)
            {
                SaveBinaryIO.WriteString(w, b.Key);
                SaveBinaryIO.WriteInt32(w, b.Value.Count);
                foreach (var p in b.Value)
                {
                    SaveBinaryIO.WriteString(w, p.Key);
                    SaveBinaryIO.WriteInt64(w, p.Value);
                }
            }
            SaveBinaryIO.WriteInt32(w, _claimedRewards.Count);
            foreach (var r in _claimedRewards) SaveBinaryIO.WriteString(w, r);
        }

        public void Deserialize(ReadOnlySpan<byte> p, int v)
        {
            ResetToDefault();
            var off = 0;
            if (!SaveBinaryIO.TryReadInt32(p, ref off, out var bc)) return;
            for (var i = 0; i < bc; i++)
            {
                if (!SaveBinaryIO.TryReadString(p, ref off, out var bid)) break;
                if (!SaveBinaryIO.TryReadInt32(p, ref off, out var pc)) break;
                var map = new Dictionary<string, long>(StringComparer.Ordinal);
                for (var j = 0; j < pc; j++)
                {
                    if (!SaveBinaryIO.TryReadString(p, ref off, out var pid)) break;
                    if (!SaveBinaryIO.TryReadInt64(p, ref off, out var sc)) break;
                    map[pid] = sc;
                }
                _boards[bid] = map;
            }
            if (SaveBinaryIO.TryReadInt32(p, ref off, out var rc))
            {
                for (var i = 0; i < rc; i++)
                    if (SaveBinaryIO.TryReadString(p, ref off, out var rk))
                        _claimedRewards.Add(rk);
            }
        }
    }

    public sealed class LeaderboardService
    {
        private readonly LeaderboardSaveModel _model;
        private readonly ISaveService _save;
        private readonly ILocalClaimLedger _claims;
        private readonly IRewardFulfillmentPort _optionalFulfillment;

        public LeaderboardService(LeaderboardSaveModel model, ISaveService save, ILocalClaimLedger claims, IRewardFulfillmentPort optionalFulfillment = null)
        {
            _model = model ?? throw new ArgumentNullException(nameof(model));
            _save = save ?? throw new ArgumentNullException(nameof(save));
            _claims = claims ?? throw new ArgumentNullException(nameof(claims));
            _optionalFulfillment = optionalFulfillment;
        }

        public OperationResult SubmitScore(string boardId, string playerId, long score, ScoreAggregationMode mode = ScoreAggregationMode.BestOnly)
        {
            if (string.IsNullOrWhiteSpace(boardId) || string.IsNullOrWhiteSpace(playerId) || score < 0)
                return OperationResult.Rejected(ErrorCode.InvalidArgument);
            var cur = _model.GetScore(boardId, playerId);
            var next = mode == ScoreAggregationMode.Cumulative ? SafeMath.SaturatingAdd(cur, score) : Math.Max(cur, score);
            if (next == cur && _model.GetBoardOrNull(boardId)?.ContainsKey(playerId) == true)
                return OperationResult.Completed(boardId);

            using (var batch = _save.BeginBatch(SaveBucket.HotProgress))
            {
                _model.SetScore(batch, boardId, playerId, next);
                return _save.Commit(batch).ToOperationResult(boardId);
            }
        }

        public IReadOnlyList<LeaderboardEntry> GetTopEntries(string boardId, int maxCount = 50)
        {
            var board = _model.GetBoardOrNull(boardId);
            if (board == null || board.Count == 0 || maxCount <= 0) return Array.Empty<LeaderboardEntry>();
            var pairs = new List<KeyValuePair<string, long>>(board);
            pairs.Sort((a, b) =>
            {
                var cmp = b.Value.CompareTo(a.Value);
                return cmp != 0 ? cmp : string.CompareOrdinal(a.Key, b.Key);
            });
            var take = Math.Min(maxCount, pairs.Count);
            var res = new List<LeaderboardEntry>(take);
            for (var i = 0; i < take; i++)
                res.Add(new LeaderboardEntry(pairs[i].Key, pairs[i].Value, i + 1));
            return res;
        }

        public int GetPlayerRank(string boardId, string playerId)
        {
            if (string.IsNullOrWhiteSpace(boardId) || string.IsNullOrWhiteSpace(playerId)) return -1;
            var board = _model.GetBoardOrNull(boardId);
            if (board == null || !board.TryGetValue(playerId, out var myScore)) return -1;
            var betterCount = 0;
            foreach (var kv in board)
            {
                if (kv.Value > myScore || (kv.Value == myScore && string.CompareOrdinal(kv.Key, playerId) < 0))
                    betterCount++;
            }
            return betterCount + 1;
        }

        public OperationResult ClaimRankReward(string boardId, string playerId, int maxRankEligible, RewardSpec reward, OperationId opId)
        {
            if (string.IsNullOrWhiteSpace(boardId) || string.IsNullOrWhiteSpace(playerId) || !opId.IsValid)
                return OperationResult.Rejected(ErrorCode.InvalidArgument);
            if (_claims.HasClaimed(opId)) return OperationResult.Completed(opId.Value);
            var rank = GetPlayerRank(boardId, playerId);
            if (rank <= 0 || rank > maxRankEligible)
                return OperationResult.Rejected(new ErrorCode("rank_not_eligible"));
            var rk = boardId + ":" + playerId;
            if (_model.HasClaimedReward(rk)) return OperationResult.Completed(opId.Value);

            using (var batch = _save.BeginBatch(SaveBucket.HotProgress))
            {
                if (!_claims.TryReserveOnce(batch, opId)) return OperationResult.Completed(opId.Value);
                _model.MarkRewardClaimed(batch, rk);
                if (_optionalFulfillment != null && reward != null)
                {
                    var g = _optionalFulfillment.PrepareGrantLocal(batch, reward, "leaderboard:" + boardId, opId);
                    if (!g.Succeeded) return g;
                }
                return _save.Commit(batch).ToOperationResult(opId.Value);
            }
        }
    }

    [HcgfModule(Id = "hcgf.kit.leaderboard", DisplayName = "HCGF Leaderboard Kit", Order = 168, Platforms = HcgfPlatforms.All)]
    [HcgfModuleCategory(ModuleCategory.LiveOps)]
    [HcgfModuleSave(LeaderboardSaveModel.Key, 1)]
    [HcgfRequiresCapability(typeof(ISaveService))]
    [HcgfRequiresCapability(typeof(ILocalClaimLedger))]
    [HcgfOptionalCapability(typeof(IRewardFulfillmentPort))]
    [HcgfProvidesCapability(typeof(LeaderboardService))]
    internal sealed class LeaderboardKitInstaller : IHcgfModuleInstaller
    {
        public void Install(IServiceRegistrar registrar, IModuleInstallContext context)
        {
            registrar.RegisterSingletonAsSelfAnd<LeaderboardSaveModel, ISaveableModel>();
            registrar.RegisterFactory<LeaderboardService>(r =>
            {
                r.TryResolve<IRewardFulfillmentPort>(out var fulfill);
                return new LeaderboardService(r.Resolve<LeaderboardSaveModel>(), r.Resolve<ISaveService>(), r.Resolve<ILocalClaimLedger>(), fulfill);
            });
        }
    }
}

using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using HCGF.Contracts.CloudSave;
using HCGF.Contracts.Save;
using HCGF.Kernel.Results;
using HCGF.Runtime.Lifecycle;

namespace Game.Bootstrap
{
    // Two independent version caches for one scratch account. Each bit is a unique badge.
    // This union is only valid for permanent unlocks, never for spendable balances.
    internal sealed class CloudRace : IDisposable
    {
        private const SaveBucket Archive = SaveBucket.ColdArchive;
        private const byte RedGold = 3, GoldBlue = 6;
        private readonly PlayerSessionService _owner;
        private readonly ICloudSaveService _a, _b;
        private readonly bool _usesBff;
        private int _step;
        private bool _busy;

        public CloudRace(PlayerSessionService owner, ICloudSaveService a, ICloudSaveService b, bool usesBff)
        {
            _owner = owner;
            _a = a;
            _b = b;
            _usesBff = usesBff;
        }

        private static string Pack(byte badges) => Convert.ToBase64String(new[] { badges });

        public async UniTask<string> NextAsync(CancellationToken ct)
        {
            if (_busy) return "Race busy";
            _busy = true;
            try
            {
                return (_usesBff ? "BFF " : "Sim ") + await RunAsync(ct);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { return "Race cancelled"; }
            finally { _busy = false; }
        }

        private async UniTask<string> RunAsync(CancellationToken ct)
        {
            if (_step == 0)
            {
                var start = await _a.PullBucketAsync(Archive, ct);
                if (!start.Succeeded) return "A read failed: " + start.Reason;
                if (start.Value.Version == 0)
                {
                    var b = await _b.PullBucketAsync(Archive, ct);
                    if (!b.Succeeded || b.Value.Version != 0) return "B needs empty archive";
                    var first = await _a.PushBucketWithCasAsync(Archive, Pack(RedGold), ct: ct);
                    if (!first.Succeeded) return "A write failed: " + first.Reason;
                    if (first.Value != 1) return "Unexpected A version";
                }
                else if (start.Value.Version != 1 || start.Value.PayloadBase64 != Pack(RedGold))
                    return "Unexpected archive. No overwrite.";
                _step++;
                return "A v1 Red+Gold. Race: B writes.";
            }
            if (_step == 1)
            {
                var stale = await _b.PushBucketWithCasAsync(Archive, Pack(GoldBlue), ct: ct);
                if (stale.Reason.Code != "cloud_version_conflict") return "B write: " + stale.Reason;
                var conflict = _b.LastConflictRemoteDocument;
                if (conflict.Version != 1 || conflict.PayloadBase64 != Pack(RedGold)) return "Unexpected remote";
                var replay = await _b.PushBucketWithCasAsync(Archive, Pack(GoldBlue), ct: ct);
                if (replay.Reason.Code != "cloud_version_conflict") return "Unsafe retry";
                _step++;
                return "B conflict. Retry blocked. Race: merge.";
            }
            if (_step == 2)
            {
                var latest = await _b.PullBucketAsync(Archive, ct);
                if (!latest.Succeeded) return "B read failed: " + latest.Reason;
                if (latest.Value.Version == 1 && latest.Value.PayloadBase64 == Pack(RedGold))
                {
                    var badges = Convert.FromBase64String(latest.Value.PayloadBase64)[0];
                    var merged = await _b.PushBucketWithCasAsync(Archive, Pack((byte)(badges | GoldBlue)), ct: ct);
                    if (!merged.Succeeded) return "Merge failed: " + merged.Reason;
                    if (merged.Value != 2) return "Unexpected merge version";
                }
                else if (latest.Value.Version != 2 || latest.Value.PayloadBase64 != Pack(RedGold | GoldBlue))
                    return "Unknown archive. No overwrite.";
                _step++;
                return "v2 Red+Gold+Blue. Race: verify.";
            }
            if (_step == 4) return await CheckAuthorityAsync(ct);
            var final = await _a.PullBucketAsync(Archive, ct);
            if (!final.Succeeded || final.Value.Version != 2 || final.Value.PayloadBase64 != Pack(RedGold | GoldBlue))
                return "Archive verification failed";
            var hot = await _a.PullAsync(ct);
            if (!hot.Succeeded || hot.Value.Version != 0 || !string.IsNullOrEmpty(hot.Value.PayloadBase64))
                return "Hot verification failed";
            // A belongs only to this lab. Offline pushes report cached versions,
            // never a new commit. The next online verification checks for drift.
            var mode = _a.Mode;
            try
            {
                _a.Mode = DataAuthorityMode.ModeA_PureOffline;
                var coldVersion = await _a.PushBucketWithCasAsync(Archive, final.Value.PayloadBase64, ct: ct);
                var hotVersion = await _a.PushWithCasAsync(Pack(0), ct: ct);
                if (!coldVersion.Succeeded || !hotVersion.Succeeded ||
                    coldVersion.Value != final.Value.Version || hotVersion.Value != hot.Value.Version)
                    return "Offline version mismatch";
                _step++;
                return $"Verified v2. 3 badges. Hot v0. Offline {coldVersion.Value}/{hotVersion.Value}";
            }
            finally { _a.Mode = mode; }
        }

        private async UniTask<string> CheckAuthorityAsync(CancellationToken ct)
        {
            static bool Blocked(OperationResult<long> result) =>
                result.Status == OperationStatus.Rejected && result.Reason == ErrorCode.PolicySuppressed;

            var mode = _a.Mode;
            try
            {
                _a.Mode = DataAuthorityMode.ModeC_HybridAuthoritative;
                var ledger = await _a.PushBucketWithCasAsync(SaveBucket.CommercialLedger, Pack(0), ct: ct);
                if (!Blocked(ledger)) return "Check ledger policy";
                _a.Mode = DataAuthorityMode.ModeD_ServerAuthoritative;
                var missing = await _a.PushWithCasAsync(Pack(0), ct: ct);
                if (!Blocked(missing)) return "Check missing proof policy";
                if (_usesBff)
                {
                    // Only the isolated scratch scope talks to the local development server.
                    var invalid = await _a.PushBucketWithCasAsync(SaveBucket.HotProgress, Pack(0),
                        serverAuthorityToken: "invalid-lab-proof", ct: ct);
                    if (!Blocked(invalid)) return invalid.Succeeded ? "Unsafe: proof accepted" : "Proof check: " + invalid.Reason;
                }
            }
            finally { _a.Mode = mode; }

            var hot = await _b.PullAsync(ct);
            var cold = await _b.PullBucketAsync(Archive, ct);
            if (!hot.Succeeded || !cold.Succeeded) return "Proof read failed. Retry.";
            if (hot.Value.Version != 0 || !string.IsNullOrEmpty(hot.Value.PayloadBase64) ||
                cold.Value.Version != 2 || cold.Value.PayloadBase64 != Pack(RedGold | GoldBlue))
                return "Unexpected save after policy check";
            _step = 3;
            return _usesBff ? "C/D blocked. Proof rejected. Hot 0 Cold 2" : "C/D blocked locally. Hot 0 Cold 2";
        }

        public void Dispose() => _owner.Dispose();
    }
}

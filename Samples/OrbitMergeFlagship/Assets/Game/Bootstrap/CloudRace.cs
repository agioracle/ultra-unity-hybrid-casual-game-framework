using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using HCGF.Contracts.CloudSave;
using HCGF.Contracts.Save;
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
        private readonly string _source;
        private int _step;
        private bool _busy;

        public CloudRace(PlayerSessionService owner, ICloudSaveService a, ICloudSaveService b, string source)
        {
            _owner = owner;
            _a = a;
            _b = b;
            _source = source;
        }

        private static string Pack(byte badges) => Convert.ToBase64String(new[] { badges });

        public async UniTask<string> NextAsync(CancellationToken ct)
        {
            if (_busy) return "Race busy";
            _busy = true;
            try
            {
                return _source + " " + await RunAsync(ct);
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
                return $"Verified v2. 3 badges. Hot v0. Offline {coldVersion.Value}/{hotVersion.Value}";
            }
            finally { _a.Mode = mode; }
        }

        public void Dispose() => _owner.Dispose();
    }
}

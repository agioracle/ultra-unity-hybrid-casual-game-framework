using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using HCGF.Contracts.CloudSave;
using System.Buffers;
using Game.Features.OrbitMerge;
using HCGF.Contracts.Save;
using HCGF.Kernel.Identity;
using HCGF.Kernel.Results;
using HCGF.Runtime.Lifecycle;
using HCGF.Runtime.Save;

namespace Game.Bootstrap
{
    // The root supplies a private session, store factory and save factory for scratch data.
    internal sealed class SaveLab : ISaveLab
    {
        private const SaveBucket Hot = SaveBucket.HotProgress;
        private readonly PlayerSessionService _session;
        private readonly PlayerSessionService _cloudSession;
        private readonly Func<string> _checkHost;
        private readonly Func<InMemoryBucketStore> _createStore;
        private readonly Func<InMemoryBucketStore, ISaveableModel[], ISaveMigrator[], ShardedSaveService> _createSave;
        private readonly Record _prefs = new Record(SaveBucket.Prefs);
        private readonly Record _ledger = new Record(SaveBucket.CommercialLedger);
        private readonly Record _archive = new Record(SaveBucket.ColdArchive);
        private InMemoryBucketStore _store;
        private ShardedSaveService _save;
        private Record _score;
        private string _account;
        private readonly Func<PlayerSessionService, InMemoryBucketStore, ShardedSaveService, IGuestAccountMigrationService> _migration;
        private readonly ICloudSaveTransport _transport;
        private readonly string _source;
        private readonly CloudRace _race;
        private readonly string _run = Guid.NewGuid().ToString("N");
        private bool _seeded, _running;

        public string Stats => $"{_account} v{_score.SchemaVersion}   Seq {_save.GetSequence(Hot)}   Score {_score.Value}   Stars {_score.Stars}" +
            (_save.RecoveryRequired ? "   LOCK" : "");

        public SaveLab(PlayerSessionService session, PlayerSessionService cloudSession, Func<InMemoryBucketStore> createStore,
            Func<InMemoryBucketStore, ISaveableModel[], ISaveMigrator[], ShardedSaveService> createSave,
            Func<PlayerSessionService, InMemoryBucketStore, ShardedSaveService, IGuestAccountMigrationService> migration,
            ICloudSaveTransport transport, string source, CloudRace race, Func<string> checkHost)
        {
            _checkHost = checkHost;
            _migration = migration;
            _transport = transport;
            _source = source;
            _race = race;
            _session = session;
            _cloudSession = cloudSession;
            _createStore = createStore;
            _createSave = createSave;
            Seed();
        }

        private void Seed()
        {
            _store = _createStore();
            Open("A", 1);
            if (!Write(_score, 10).Succeeded) throw new InvalidOperationException("Save Lab seed failed");
        }

        private void Open(string account, int schema)
        {
            _account = account;
            _session.SignIn(Scope(account), account == "B");
            _score = new Record(Hot, schema);
            _save = _createSave(_store, new[] { _score, _prefs, _ledger, _archive },
                new[] { new AddStars() });
            _save.LoadForCurrentSession();
        }

        private SaveCommitResult Write(Record model, int delta)
        {
            using var batch = _save.BeginBatch(model.Bucket);
            model.Add(batch, delta);
            return _save.Commit(batch);
        }

        private string Inspect() => $"Device {_prefs.Value}   Archive {_archive.Value}   Ledger {_ledger.Value}";

        // Fixed development namespace. At most two small HotProgress frames, even across restarts.
        internal static string CheckHost(ISaveBucketStore host, Func<Record, ShardedSaveService> open)
        {
            try
            {
                var counter = new Record(Hot);
                var save = open(counter);
                save.LoadForCurrentSession();
                long before = save.GetSequence(Hot);
                if (save.LastLoadHadCorruption || before != counter.Value || before >= int.MaxValue)
                    return "Host check failed. Kept slots.";
                using var batch = save.BeginBatch(Hot);
                counter.Add(batch, 1);
                var result = save.Commit(batch);
                if (!result.Succeeded) return "Host " + result.Status + " " + result.Reason;
                var recovered = new Record(Hot);
                var reload = open(recovered);
                reload.LoadForCurrentSession();
                if (reload.LastLoadHadCorruption || recovered.Value != before + 1 || reload.GetSequence(Hot) != before + 1)
                    return "Host readback failed.";
                var remaining = host.GetRemainingCapacityBytes();
                string free = remaining.HasValue ? (remaining.Value / 1024) + " KiB" : "unknown";
                return $"Host {before} -> {recovered.Value} verified. Free {free}";
            }
            catch (Exception) { return "Host storage unavailable."; }
        }

        public string Tap(int index)
        {
            if (index == 20) return _checkHost?.Invoke() ?? "Development only.";
            if (_save.RecoveryRequired && index != 8 && index != 15)
                return "Write uncertain. Tap Retry to replay the frame.";
            switch (index)
            {
                case 0:
                    Seed();
                    return "Fresh memory store. Upgrade reads v1.";
                case 1:
                    Open(_account, 2);
                    return "v2 in memory. Tap +10 to persist.";
                case 2: return Write(_score, 10).Status.ToString();
                case 3:
                    _save.LoadForCurrentSession();
                    return _save.LastLoadHadCorruption ? "CRC failed. Check sequence." : "Reloaded";
                case 4:
                    long seq = _save.GetSequence(Hot);
                    if (seq == 0) return "No frame to damage.";
                    _store.CorruptSlotByte(_session.Current.Scope.StorageId, Hot, (int)(seq % 2));
                    _save.LoadForCurrentSession();
                    return !_save.LastLoadHadCorruption ? "No damage detected" :
                        _save.GetSequence(Hot) == 0 ? "CRC failed. No valid slot." : "CRC failed. Older slot restored.";
                case 5:
                case 6:
                case 7:
                    if (index == 5) _store.SimulatedRemainingBytes = 0;
                    else _store.NextWriteOutcome = index == 6 ? BucketWriteOutcome.Failed : BucketWriteOutcome.Indeterminate;
                    try
                    {
                        var result = Write(_score, 10);
                        return result.Status + " " + result.Reason;
                    }
                    finally
                    {
                        _store.SimulatedRemainingBytes = null;
                        _store.NextWriteOutcome = BucketWriteOutcome.Succeeded;
                    }
                case 8: return _save.RecoveryRequired ? "Replay " + _save.RetryPendingRecovery().Status : "Nothing pending";
                case 9:
                case 10:
                case 11:
                    var target = index == 9 ? _prefs : index == 10 ? _archive : _ledger;
                    return Write(target, 1).Succeeded ? Inspect() : "Commit failed";
                case 12:
                case 13:
                    Open(index == 12 ? "A" : "B", _score.SchemaVersion);
                    return Inspect();
                case 14: return _save.ResetProgress().Succeeded ? Inspect() : "Reset failed";
                default: return Inspect();
            }
        }

        private static PlatformScope Scope(string account) =>
            new PlatformScope("com.studio.savelab", "memory", PlayerId.Parse("lab_" + account));

        public async UniTask<string> MoveAsync(bool cloud, CancellationToken ct)
        {
            if (_running || _save.RecoveryRequired) return "Busy. Finish pending writes first.";
            if (!cloud)
            {
                Open("B", 2);
                var local = _migration(_session, _store, _save);
                local.Mode = DataAuthorityMode.ModeA_PureOffline;
                var moved = await local.MigrateGuestAccountAsync(Scope("A"), Scope("B"),
                    OperationId.Compose("lab", "local"), ct);
                return moved.Succeeded ? "A to B. " + Inspect() : "Kept A. " + moved.Reason;
            }

            if (_transport == null) return "Development only";
            _running = true;
            try
            {
                // Isolated cloud-only pair. Repeat the same operation after a lost response.
                var from = Scope("guest_" + _run);
                var to = Scope("member_" + _run);
                const string payload = "b3JiaXQ=";
                if (!_seeded)
                {
                    var put = await _transport.PutCasAsync(from.StorageId, 0, payload, ct);
                    if (!put.Succeeded || (!put.Value.Succeeded &&
                        !(put.Value.Conflict && put.Value.RemoteDocument.PayloadBase64 == payload)))
                        return _source + " guest write failed";
                    _seeded = true;
                }
                _cloudSession.SignIn(to, true);
                var service = _migration(_cloudSession, null, null);
                var id = OperationId.Compose("orbit", _run);
                var result = await service.MigrateGuestAccountAsync(from, to, id, ct);
                if (!result.Succeeded) return _source + " move: " + result.Reason;
                var replay = await service.MigrateGuestAccountAsync(from, to, id, ct);
                var stale = await _transport.PutCasAsync(from.StorageId, 0, payload, ct);
                var member = await _transport.GetLatestAsync(to.StorageId, ct);
                var guest = await _transport.GetLatestAsync(from.StorageId, ct);
                var guestRetired = _source == "BFF"
                    ? (!guest.Succeeded && guest.Reason == ErrorCode.OwnerChanged)
                    : ((guest.Succeeded && guest.Value.Version == 0 && string.IsNullOrEmpty(guest.Value.PayloadBase64)) ||
                       (!guest.Succeeded && guest.Reason == ErrorCode.OwnerChanged));
                return replay.Succeeded && !stale.Succeeded && stale.Reason == ErrorCode.OwnerChanged &&
                    member.Succeeded && member.Value.Version == 1 &&
                    member.Value.PayloadBase64 == payload && guestRetired
                    ? _source + " guest v0, member v1, replay OK, stale blocked"
                    : _source + " move not verified";
            }
            finally { _running = false; }
        }

        public UniTask<string> RaceAsync(CancellationToken ct) =>
            _race == null ? UniTask.FromResult("Development only") : _race.NextAsync(ct);

        public void Dispose()
        {
            _race?.Dispose();
            _cloudSession.Dispose();
            _session.Dispose();
        }

        internal sealed class Record : ISaveableModel
        {
            public string SaveKey => "lab." + Bucket;
            public SaveBucket Bucket { get; }
            public int SchemaVersion { get; }
            public int Value { get; private set; }
            public int Stars { get; private set; }

            public Record(SaveBucket bucket, int version = 1) { Bucket = bucket; SchemaVersion = version; }

            public void Add(ISaveBatch batch, int delta)
            {
                batch.MarkDirty(this);
                Value += delta;
            }

            public void ResetToDefault() => Value = Stars = 0;

            public void Serialize(IBufferWriter<byte> writer)
            {
                SaveBinaryIO.WriteInt32(writer, Value);
                if (SchemaVersion == 2) SaveBinaryIO.WriteInt32(writer, Stars);
            }

            public void Deserialize(ReadOnlySpan<byte> data, int schemaVersion)
            {
                int offset = 0, stars = 0;
                if (schemaVersion != SchemaVersion || !SaveBinaryIO.TryReadInt32(data, ref offset, out int value) ||
                    (schemaVersion == 2 && !SaveBinaryIO.TryReadInt32(data, ref offset, out stars)) || offset != data.Length)
                    throw new InvalidOperationException("Invalid Save Lab record.");
                Value = value;
                Stars = stars;
            }
        }

        private sealed class AddStars : ISaveMigrator
        {
            public string SaveKey => "lab." + Hot;
            public int FromVersion => 1;
            public int ToVersion => 2;

            public byte[] Migrate(ReadOnlySpan<byte> oldPayload)
            {
                int offset = 0;
                if (!SaveBinaryIO.TryReadInt32(oldPayload, ref offset, out int score) || offset != oldPayload.Length)
                    throw new InvalidOperationException("Invalid v1 score.");
                var writer = new SaveByteBufferWriter();
                SaveBinaryIO.WriteInt32(writer, score);
                SaveBinaryIO.WriteInt32(writer, score / 10);
                return writer.WrittenSpan.ToArray();
            }
        }
    }
}

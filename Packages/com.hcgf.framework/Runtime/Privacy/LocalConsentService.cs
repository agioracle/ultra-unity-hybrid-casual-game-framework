using System;
using System.Buffers;
using System.Threading;
using Cysharp.Threading.Tasks;
using HCGF.Contracts.Privacy;
using HCGF.Contracts.Save;

namespace HCGF.Runtime.Privacy
{
    /// <summary>
    /// Device-scoped privacy consent persistence in SaveBucket.Prefs.
    /// Defaults strictly to ConsentState.Unknown (Fail-Closed).
    /// </summary>
    [HCGF.Contracts.Modules.Preserve]
    public sealed class ConsentPrefsModel : ISaveableModel
    {
        public const string Key = "hcgf.privacy.consent";
        public string SaveKey => Key;
        public int SchemaVersion => 1;
        public SaveBucket Bucket => SaveBucket.Prefs;

        public ConsentState State { get; private set; } = ConsentState.Unknown;

        public void SetState(ISaveBatch prefsBatch, ConsentState next)
        {
            if (prefsBatch == null) throw new ArgumentNullException(nameof(prefsBatch));
            if (prefsBatch.Bucket != SaveBucket.Prefs)
                throw new InvalidOperationException("ConsentPrefsModel must mutate in SaveBucket.Prefs.");
            if (State == next) return;
            prefsBatch.MarkDirty(this);
            State = next;
        }

        public void ResetToDefault() => State = ConsentState.Unknown;

        public void Serialize(IBufferWriter<byte> w) => SaveBinaryIO.WriteByte(w, (byte)State);

        public void Deserialize(ReadOnlySpan<byte> p, int schemaVersion)
        {
            ResetToDefault();
            var off = 0;
            if (SaveBinaryIO.TryReadByte(p, ref off, out var b) && b <= (byte)ConsentState.Denied)
                State = (ConsentState)b;
        }
    }

    /// <summary>
    /// Standard production fail-closed IConsentService backed by ConsentPrefsModel.
    /// AllowsThirdPartySdks is true ONLY when explicitly GrantedPersonalized or GrantedNonPersonalized.
    /// Registered in CoreRuntimeModule so Boot, Analytics, Attribution, Ads, and IAP all share one compliance gate.
    /// </summary>
    public sealed class LocalConsentService : IConsentService, IConsentChangeSource
    {
        private readonly ConsentPrefsModel _model;
        private readonly ISaveService _save;
        private readonly Func<CancellationToken, UniTask<ConsentState>> _promptBridge;

        // A decision (including resetting Unknown to Unknown) supersedes outstanding prompts.
        private int _decisionVersion;

        public event Action ConsentChanged;

        public ConsentState CurrentState => _model.State;

        public bool AllowsThirdPartySdks =>
            _model.State == ConsentState.GrantedPersonalized ||
            _model.State == ConsentState.GrantedNonPersonalized;

        public LocalConsentService(
            ConsentPrefsModel model,
            ISaveService save = null,
            Func<CancellationToken, UniTask<ConsentState>> promptBridge = null)
        {
            _model = model ?? throw new ArgumentNullException(nameof(model));
            _save = save;
            _promptBridge = promptBridge;
        }

        public void ApplyDecision(ConsentState state)
        {
            unchecked { _decisionVersion++; }
            var before = CurrentState;
            if (_save != null && _save.IsLoaded)
            {
                using var batch = _save.BeginBatch(SaveBucket.Prefs);
                _model.SetState(batch, state);
                _save.Commit(batch);
            }
            else
            {
                var dummy = new MemoryPrefsBatch();
                _model.SetState(dummy, state);
            }
            if (CurrentState != before) ConsentChanged?.Invoke();
        }

        public async UniTask<ConsentState> EnsureConsentAsync(CancellationToken ct = default)
        {
            ct.ThrowIfCancellationRequested();
            if (CurrentState != ConsentState.Unknown)
                return CurrentState;
            if (_promptBridge == null)
                return ConsentState.Unknown;

            var version = _decisionVersion;
            var chosen = await _promptBridge(ct);
            ct.ThrowIfCancellationRequested();
            if (version == _decisionVersion && CurrentState == ConsentState.Unknown && chosen != ConsentState.Unknown)
                ApplyDecision(chosen);
            return CurrentState;
        }

        private sealed class MemoryPrefsBatch : ISaveBatch
        {
            public SaveBucket Bucket => SaveBucket.Prefs;
            public void MarkDirty(ISaveableModel model) { }
            public void Dispose() { }
        }
    }
}

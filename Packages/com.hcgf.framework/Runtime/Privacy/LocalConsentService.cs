using System;
using System.Buffers;
using System.Threading;
using Cysharp.Threading.Tasks;
using HCGF.Contracts.Privacy;
using HCGF.Contracts.Save;
using HCGF.Runtime.Diagnostics;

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
        public int SchemaVersion => 2;
        public SaveBucket Bucket => SaveBucket.Prefs;

        public ConsentState State { get; private set; } = ConsentState.Unknown;
        public long GrantEpoch { get; private set; }

        public void SetState(ISaveBatch prefsBatch, ConsentState next)
            => SetState(prefsBatch, next, State != ConsentState.GrantedPersonalized && State != ConsentState.GrantedNonPersonalized);

        internal void SetState(ISaveBatch prefsBatch, ConsentState next, bool wasRestricted)
        {
            if (prefsBatch == null) throw new ArgumentNullException(nameof(prefsBatch));
            if (prefsBatch.Bucket != SaveBucket.Prefs)
                throw new InvalidOperationException("ConsentPrefsModel must mutate in SaveBucket.Prefs.");
            var freshGrant = wasRestricted && (next == ConsentState.GrantedPersonalized || next == ConsentState.GrantedNonPersonalized);
            if (State == next && !freshGrant) return;
            prefsBatch.MarkDirty(this);
            if (freshGrant) GrantEpoch = checked(GrantEpoch + 1);
            State = next;
        }

        public void ResetToDefault()
        {
            State = ConsentState.Unknown;
            GrantEpoch = 0;
        }

        public void Serialize(IBufferWriter<byte> w)
        {
            SaveBinaryIO.WriteByte(w, (byte)State);
            SaveBinaryIO.WriteInt64(w, GrantEpoch);
        }

        public void Deserialize(ReadOnlySpan<byte> p, int schemaVersion)
        {
            ResetToDefault();
            var off = 0;
            if (SaveBinaryIO.TryReadByte(p, ref off, out var b) && b <= (byte)ConsentState.Denied &&
                SaveBinaryIO.TryReadInt64(p, ref off, out var epoch) && epoch >= 0)
            {
                GrantEpoch = epoch;
                State = (ConsentState)b;
            }
        }
    }

    /// <summary>
    /// Standard production fail-closed IConsentService backed by ConsentPrefsModel.
    /// AllowsThirdPartySdks is true ONLY when explicitly GrantedPersonalized or GrantedNonPersonalized.
    /// Registered in CoreRuntimeModule so Boot, Analytics, Attribution, Ads, and IAP all share one compliance gate.
    /// </summary>
    public sealed class LocalConsentService : IConsentService, IConsentChangeSource, IConsentPersistenceStatus
    {
        private readonly ConsentPrefsModel _model;
        private readonly ISaveService _save;
        private readonly Func<CancellationToken, UniTask<ConsentState>> _promptBridge;

        // A decision (including resetting Unknown to Unknown) supersedes outstanding prompts.
        private int _decisionVersion;
        private (ConsentState State, long Epoch)? _beforeCommit;

        public event Action ConsentChanged;

        // Save rollback restores the model. It must never restore permission in this session.
        private ConsentState? _restriction;
        private bool _needsRecovery;
        public bool HasUnsavedDecision => _restriction.HasValue;
        public long GrantEpoch => _model.GrantEpoch;
        public ConsentState CurrentState => _restriction ?? _model.State;
        public bool AllowsThirdPartySdks =>
            CurrentState == ConsentState.GrantedPersonalized ||
            CurrentState == ConsentState.GrantedNonPersonalized;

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
            var version = unchecked(++_decisionVersion);
            var before = CurrentState;
            var wasRestricted = !AllowsThirdPartySdks;
            _beforeCommit ??= (before, GrantEpoch);
            if (_save == null)
            {
                _model.SetState(new MemoryPrefsBatch(), state);
            }
            else
            {
                // Do not expose an unconfirmed grant, even during a synchronous store callback.
                _restriction = state == ConsentState.Denied || before == ConsentState.Denied
                    ? ConsentState.Denied : ConsentState.Unknown;
                try
                {
                    if (_save.IsLoaded && TryPersist(state, version, wasRestricted) && version == _decisionVersion)
                        _restriction = null;
                }
                catch (Exception ex) when (ex is InvalidOperationException || ex is System.IO.IOException || ex is UnauthorizedAccessException)
                {
                    /* Storage unavailable, access denied, or save busy. Keep restriction fail-closed. */
                }
                catch (Exception ex)
                {
                    try { HcgfLog.Error("privacy", "Unexpected error persisting privacy decision; keeping fail-closed restriction.", ex); }
                    catch (Exception) { }
                }
            }
            if (version != _decisionVersion) return;
            var initial = _beforeCommit.Value;
            _beforeCommit = null;
            var observers = ConsentChanged;
            if ((CurrentState == initial.State && (!AllowsThirdPartySdks || GrantEpoch == initial.Epoch)) || observers == null) return;
            foreach (Action notify in observers.GetInvocationList())
            {
                try { notify(); }
                catch (Exception ex)
                {
                    try { HcgfLog.Error("privacy", "Consent observer failed.", ex); }
                    catch (Exception) { /* Even a broken log sink must not stop withdrawal cleanup. */ }
                }
            }
        }

        private bool TryPersist(ConsentState state, int version, bool wasRestricted)
        {
            if (_needsRecovery && _save.RecoveryRequired && !_save.RetryPendingRecovery().Succeeded)
                return false;
            if (version != _decisionVersion) return false;
            _needsRecovery = false;
            using var batch = _save.BeginBatch(SaveBucket.Prefs);
            _model.SetState(batch, state, wasRestricted);
            var result = _save.Commit(batch);
            // Commit may synchronously publish a newer decision with its own recovery state.
            if (version == _decisionVersion) _needsRecovery = result.Status == SaveCommitStatus.Indeterminate;
            return result.Succeeded;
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

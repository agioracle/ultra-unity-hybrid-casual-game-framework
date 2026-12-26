using System;
using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using HCGF.Contracts.Network;
using HCGF.Contracts.Config;
using Game.Features.OrbitMerge;
using HCGF.Config;
using HCGF.Contracts.Lifecycle;
using HCGF.Kernel.Time;

namespace Game.Bootstrap
{
    internal sealed class MeteorSource : IRemoteConfigSource
    {
        [Serializable]
        private sealed class Payload
        {
            public string scopeId = "";
            public int interval = 0;
        }

        private readonly IBffHttpClient _client;
        private readonly IPlayerSession _session;
        public bool Enabled => _client != null;
        public bool ProbeFailure { get; set; }
        public string Status { get; private set; }

        public MeteorSource(IBffHttpClient client, IPlayerSession session)
        {
            _client = client;
            _session = session;
        }

        public async UniTask<(string Version, IReadOnlyDictionary<string, string> Values, IReadOnlyDictionary<string, bool> Switches)>
            LoadAsync(CancellationToken ct)
        {
            var player = _session.Current;
            Status = "BFF unavailable";
            if (!Enabled || !player.IsReady) throw new InvalidOperationException(Status);
            var path = "/v1/dev/meteor" + (ProbeFailure ? "?fault=503" : "");
            var response = await _client.GetAuthenticatedAsync(player.Scope.StorageId, path, allowRetry: false, ct: ct);
            ct.ThrowIfCancellationRequested();
            if (!_session.IsCurrent(player)) throw new InvalidOperationException("Session changed");
            if (!response.IsSuccess)
            {
                // Mini game bridges can synthesize 500 on connection failure. Only report errors defined by the Meteor endpoint.
                if (response.StatusCode == 401 || response.StatusCode == 404 || response.StatusCode == 503)
                    Status = $"HTTP {response.StatusCode}";
                throw new InvalidOperationException(Status);
            }
            Status = "Invalid payload";
            var data = UnityEngine.JsonUtility.FromJson<Payload>(response.Body);
            if (data == null || data.scopeId != player.Scope.StorageId || data.interval < 2 || data.interval > 6)
                throw new InvalidOperationException(Status);
            var interval = data.interval.ToString(System.Globalization.CultureInfo.InvariantCulture);
            return ("go-" + interval, new Dictionary<string, string> { [ConfigPanel.IntervalKey] = interval }, null);
        }
    }

    internal sealed class MeteorPolicy : IMeteorPolicy
    {
        private readonly FiveLayerRemoteConfigService _config;
        private readonly IPlayerSession _session;
        private readonly IClock _clock;
        private readonly ExperimentSaveModel _store;
        private readonly MeteorSource _source;
        private CancellationTokenSource _pending;

        public MeteorPolicy(FiveLayerRemoteConfigService config, IPlayerSession session,
            IClock clock, ExperimentSaveModel store, MeteorSource source)
        {
            _config = config;
            _session = session;
            _clock = clock;
            _store = store;
            _source = source;
            _config.SetNumericRange(ConfigPanel.IntervalKey, 2, 6);
            _config.SetStaticDefault(ConfigPanel.IntervalKey, "2");
        }

        public bool Frozen => _config.IsSessionSnapshotFrozen;
        public bool Enrolled { get; private set; }
        public string FirstExposure =>
            _store.Records.TryGetValue(ConfigPanel.ExperimentKey, out var record) && record.Exposed
                ? $"First {record.Variant}   Sector {record.FirstExposureLevel}   UTC {record.FirstExposureUtcMs}"
                : "No exposure recorded";

        public void ApplyTestPayload(string version, string value)
        {
            // Local development fixture. ApplyRemotePayload replaces the entire remote layer.
            var payload = new Dictionary<string, string>();
            if (value != null) payload[ConfigPanel.IntervalKey] = value;
            _config.ApplyRemotePayload(version, payload);
        }

        public void CancelFetch()
        {
            var old = _pending;
            _pending = null;
            _source.ProbeFailure = false;
            old?.Cancel();
        }

        public async UniTask<string> FetchAsync(bool fail, CancellationToken ct)
        {
            CancelFetch();
            if (!_source.Enabled) return "BFF off. Set a development port.";
            using var pending = CancellationTokenSource.CreateLinkedTokenSource(ct);
            _pending = pending;
            _source.ProbeFailure = fail;
            try
            {
                var ok = await _config.FetchAsync(pending.Token);
                if (pending.IsCancellationRequested) return null;
                return ok ? "BFF applied. Check Drop or Thaw." : (_source.Status ?? "Fetch failed") + ". Kept previous values.";
            }
            catch (OperationCanceledException) when (pending.IsCancellationRequested) { return null; }
            finally
            {
                if (ReferenceEquals(_pending, pending))
                {
                    _source.ProbeFailure = false;
                    _pending = null;
                }
            }
        }

        public bool Rollback() => _config.RollbackToPreviousVersion();
        public void SetExperiment(bool eligible)
        {
            var definition = new ExperimentDefinition(ConfigPanel.ExperimentKey, new[] { "A", "B" })
            {
                EligibilityPredicate = player => eligible && player.IsValid
            };
            definition.VariantParameters["A"] = new Dictionary<string, string> { [ConfigPanel.IntervalKey] = "5" };
            definition.VariantParameters["B"] = new Dictionary<string, string> { [ConfigPanel.IntervalKey] = "6" };
            var playerId = _session.Current.Scope.PlayerId;
            _config.RegisterExperiment(definition, playerId);
            Enrolled = eligible && playerId.IsValid;
        }

        public void RecordStart(int sector) =>
            _config.RecordExposure(ConfigPanel.ExperimentKey, sector, _clock.UtcNowMilliseconds);

        public void Stop(bool stopped) => _config.SetEmergencySwitch(ConfigPanel.StopKey, stopped);
        public void SetFrozen(bool frozen)
        {
            if (frozen) _config.FreezeSessionSnapshot();
            else _config.UnfreezeSessionSnapshot();
        }
    }
}

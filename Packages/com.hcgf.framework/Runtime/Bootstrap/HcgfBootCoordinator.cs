using System;
using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using HCGF.Contracts.Config;
using HCGF.Contracts.Lifecycle;
using HCGF.Contracts.Modules;
using HCGF.Contracts.Platform;
using HCGF.Contracts.Privacy;
using HCGF.Contracts.Save;
using HCGF.Kernel.Identity;
using HCGF.Runtime.Lifecycle;

namespace HCGF.Runtime.Bootstrap
{
    public sealed class HcgfBootMetadata
    {
        public string[] RegisteredModuleIds { get; set; } = Array.Empty<string>();
        public string[] DeactivatedModuleIds { get; set; } = Array.Empty<string>();
        public (Type Capability, string ModuleId)[] ProvidedCapabilities { get; set; } = Array.Empty<(Type, string)>();
    }

    public sealed class HcgfBootOptions
    {
        public string GameId { get; set; } = "com.studio.game";
        /// <summary>Optional platform storage key override; when blank, derived automatically from IPlatform.Kind.</summary>
        public string PlatformKey { get; set; } = string.Empty;
        public string DefaultPlayerId { get; set; } = "local_player";
        public bool AutoSignInDefaultPlayer { get; set; } = true;
        /// <summary>Whether the auto-signed-in local player starts authenticated (false = honest guest session).</summary>
        public bool AutoSignInAuthenticated { get; set; } = false;
    }

    /// <summary>
    /// Standard three-stage game boot orchestrator eliminating 150+ lines of repetitive BootEntry
    /// boilerplate per project while preserving readiness fencing, fail-closed consent, and recovery.
    /// </summary>
    public sealed class HcgfBootCoordinator
    {
        private readonly IPlayerSession _session;
        private readonly ISaveService _save;
        private readonly StagedBootPipeline _pipeline;
        private readonly CapabilityReadinessService _readiness;
        private readonly IPrivacy _consent;
        private readonly IPlatform _platform;
        private readonly IConfigService _config;

        public bool FirstInteractiveReached { get; private set; }
        public bool CommercialReadyReached => _pipeline != null && _pipeline.CommercialReadyReached;

        public HcgfBootCoordinator(
            IPlayerSession session,
            ISaveService save,
            StagedBootPipeline pipeline,
            CapabilityReadinessService readiness = null,
            IPrivacy consent = null,
            IPlatform platform = null,
            IConfigService config = null)
        {
            _session = session ?? throw new ArgumentNullException(nameof(session));
            _save = save ?? throw new ArgumentNullException(nameof(save));
            _pipeline = pipeline ?? throw new ArgumentNullException(nameof(pipeline));
            _readiness = readiness;
            _consent = consent;
            _platform = platform;
            _config = config;
        }

        public async UniTask RunAsync(
            HcgfBootMetadata metadata,
            HcgfBootOptions options,
            Func<CancellationToken, UniTask> onFirstInteractive,
            CancellationToken ct = default)
        {
            options = options ?? new HcgfBootOptions();
            SeedReadiness(metadata);

            if (_platform != null)
                await _platform.InitializeAsync(ct);

            if (_config != null)
                await _config.LoadAllAsync(ct);

            if (!_session.Current.IsReady && options.AutoSignInDefaultPlayer && _session is PlayerSessionService ps)
            {
                var platformKey = ResolvePlatformKey(options.PlatformKey, _platform);
                var scope = new PlatformScope(
                    string.IsNullOrWhiteSpace(options.GameId) ? "com.studio.game" : options.GameId,
                    platformKey,
                    PlayerId.Parse(string.IsNullOrWhiteSpace(options.DefaultPlayerId) ? "local_player" : options.DefaultPlayerId));
                ps.SignIn(scope, isAuthenticated: options.AutoSignInAuthenticated);
            }

            if (_session.Current.IsReady && !_save.IsLoaded)
                _save.LoadForCurrentSession();

            await _pipeline.RunStage0Async(_ => UniTask.CompletedTask, ct);
            EnableStage(commercial: false);

            if (onFirstInteractive != null)
                await onFirstInteractive(ct);
            FirstInteractiveReached = true;

            await _pipeline.RunBackgroundAndCommercialStagesAsync(ct);
            if (ct.IsCancellationRequested || _readiness == null) return;
            // Existing callers can resume the pipeline directly after the consent dialog.
            // Observe the same barrier for that path and for an explicit Stage 2 retry.
            _pipeline.CommercialReady -= EnableCommercialModules;
            if (_pipeline.CommercialReadyReached) EnableCommercialModules();
            else _pipeline.CommercialReady += EnableCommercialModules;
        }

        public UniTask<int> ResumeConsentGatedStepsAsync(CancellationToken ct = default)
            => _pipeline.ResumeConsentGatedStepsAsync(ct);

        private void EnableCommercialModules() => EnableStage(commercial: true);

        private void SeedReadiness(HcgfBootMetadata metadata)
        {
            if (_readiness == null || metadata == null) return;
            _readiness.SeedFromBootstrap(metadata.RegisteredModuleIds, metadata.DeactivatedModuleIds);
            Func<bool> adsAllowed = () => _consent != null && _consent.AllowsThirdPartySdks;
            if (metadata.ProvidedCapabilities == null) return;
            for (var i = 0; i < metadata.ProvidedCapabilities.Length; i++)
            {
                var binding = metadata.ProvidedCapabilities[i];
                _readiness.BindCapability(
                    binding.Capability,
                    binding.ModuleId,
                    binding.ModuleId == "hcgf.monetization.ads" ? adsAllowed : null);
            }
        }

        private void EnableStage(bool commercial)
        {
            if (_readiness == null) return;
            var ids = _readiness.GetRegisteredModuleIds();
            for (var i = 0; i < ids.Count; i++)
            {
                var id = ids[i];
                if (id.StartsWith("hcgf.monetization.", StringComparison.Ordinal) == commercial &&
                    _readiness.GetModuleState(id) == ModuleLifecycleState.Registered)
                {
                    _readiness.SetModuleState(id, ModuleLifecycleState.Ready);
                }
            }
            _readiness.MarkAllReadyEnabled();
        }

        private static string ResolvePlatformKey(string explicitKey, IPlatform platform)
        {
            if (!string.IsNullOrWhiteSpace(explicitKey))
                return explicitKey.Trim();
            if (platform == null)
                return "app";
            switch (platform.Kind)
            {
                case PlatformKind.WeChatMiniGame: return "wx";
                case PlatformKind.DouyinMiniGame: return "dy";
                case PlatformKind.Ios: return "ios";
                case PlatformKind.Android: return "android";
                case PlatformKind.WebGl: return "webgl";
                default: return "app";
            }
        }
    }
}

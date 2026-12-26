using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using HCGF.Contracts.Network;
using HCGF.Contracts.Modules;
using HCGF.Contracts.Monetization;
using HCGF.Contracts.Debug;
using HCGF.Contracts.Time;
using HCGF.Debug;
using HCGF.Kernel.Time;
using Game.Features.OrbitMerge;

namespace Game.Bootstrap
{
    // Scope-local milestones measured from BootAsync, never from the simulated lab clock.
    public sealed class BootTimings
    {
        private readonly IClock _clock;
        private long _start;
        public long PlatformMs { get; private set; } = -1;
        public long ConfigMs { get; private set; } = -1;
        public long HudMs { get; private set; } = -1;
        public long CommercialMs { get; private set; } = -1;
        public BootTimings(IClock clock) => _clock = clock;
        private long Elapsed => _clock.MonotonicMilliseconds - _start;
        internal void Begin() => _start = _clock.MonotonicMilliseconds;
        internal void Platform() => PlatformMs = Elapsed;
        internal void Config() => ConfigMs = Elapsed;
        internal void Hud() => HudMs = Elapsed;
        internal void Commercial() => CommercialMs = Elapsed;
    }

    // The clock and fault source belong only to this panel. Never attach them to the live bridge.
    internal sealed class DebugLab : IDebugLab
    {
        private const long Day = 86400000L;
        private const long Epoch = 20000 * Day;
        private readonly DebugCommandRegistry _commands;
        private readonly RuntimeSimulationFaultSource _faults;
        private readonly Func<ManualClock, ISimulationFaultSource, ITrustedClock> _factory;
        private readonly IBffHttpClient _bff;
        private readonly ITrustedClock _gameClock;
        private CancellationTokenSource _pending;
        private ManualClock _wall;
        private ITrustedClock _clock;
        private IDisposable _owner;
        private int _points, _claims;
        private readonly IModuleReadinessRegistry _modules;
        private int _page;
        private readonly BootTimings _boot;
        private (string Contract, string Id, ProviderKind Kind)[] _providers;
        private int _providerPage;
        private string _diagnosticStats;
        private long _lastDay;

        public DebugLab(DebugCommandRegistry commands, RuntimeSimulationFaultSource faults,
            Func<ManualClock, ISimulationFaultSource, ITrustedClock> factory,
            IBffHttpClient bff = null, ITrustedClock gameClock = null, IModuleReadinessRegistry modules = null, BootTimings boot = null)
        {
            _commands = commands;
            _faults = faults;
            _factory = factory;
            _bff = bff;
            _gameClock = gameClock;
            _modules = modules;
            _boot = boot;
        }

        private long Seconds => (_clock.UtcNowMilliseconds - Epoch) / 1000;
        private string Unavailable => _modules == null ? "Development only" : "Debug off. Inspect Modules or Providers.";
        public string Stats => _diagnosticStats ?? (_commands == null ? "Disabled" :
            $"Points {_points}   Claims {_claims}   T {Seconds}s   {_clock.TrustState}");

        public string Open()
        {
            Dispose();
            _points = _claims = 0;
            _page = _providerPage = 0;
            _diagnosticStats = null;
            if (_commands == null) return Unavailable;
            _lastDay = -1;
            _wall = new ManualClock(Epoch);
            _clock = _factory(_wall, _faults);
            return "Bind, Run, Swap, Run. Simulated clock only.";
        }

        public string Tap(int index)
        {
            _diagnosticStats = null;
            if (index == 15) return Open();
            if (index == 13 && _modules != null) return NextModule();
            if (index == 16 && _boot != null) return NextProvider();
            if (_commands == null) return Unavailable;
            switch (index)
            {
                case 0:
                case 2:
                    int reward = index == 0 ? 1 : 5;
                    var previous = _owner;
                    _owner = _commands.Register("ClockLab", "Tick", () => _points += reward);
                    previous?.Dispose();
                    return $"Tick bound +{reward}";
                case 1: return _commands.TryInvoke("ClockLab", "Tick") ? "Tick executed" : "Tick not bound";
                case 3: _owner?.Dispose(); _owner = null; return "Tick released";
                case 4: _wall.AdvanceMilliseconds(10000); return "Elapsed 10s";
                case 5: _wall.TamperWallClockMilliseconds(-120000); return "Wall clock -120s";
                case 6: _wall.TamperWallClockMilliseconds(Day); return "Wall clock +1 day";
                case 7:
                    _clock.ApplyServerAnchor(Epoch + _wall.MonotonicMilliseconds);
                    return "Simulated server time applied";
                case 8:
                case 9:
                    _faults.SetSnapshot(new SimulationFaultSnapshot(false, 0, false, false, false, index == 8 ? Day : -Day));
                    return index == 8 ? "Fault +1 day" : "Fault -1 day";
                case 10: _faults.ClearAll(); return "Fault cleared";
                case 11:
                    if (_clock.TrustState != ClockTrustState.ServerAnchored) return "Anchor required";
                    long day = _clock.UtcNowMilliseconds / Day;
                    if (day <= _lastDay) return "Already claimed or older day";
                    _lastDay = day;
                    _claims++;
                    return "Lab claim accepted";
                case 12: return $"Wall {(_wall.UtcNowMilliseconds - Epoch) / 1000}s   Elapsed {_wall.MonotonicMilliseconds / 1000}s   Fault {_faults.Current.ClockOffsetMs / 1000}s";
                default: return "Unknown command";
            }
        }

        private string NextProvider()
        {
            if (_boot == null) return "Boot data unavailable";
            _providers ??= HCGF.Generated.HcgfGeneratedBootstrap.GetSelectedProviders();
            int page = _providerPage;
            _providerPage = (page + 1) % (_providers.Length + 1);
            if (page == 0)
            {
                _diagnosticStats = $"Boot ms   Platform {_boot.PlatformMs}   Config {_boot.ConfigMs}";
                return $"HUD {_boot.HudMs} ms   Commercial {_boot.CommercialMs} ms   Providers {_providers.Length}";
            }
            var item = _providers[page - 1];
            string contract = item.Contract.Substring(item.Contract.LastIndexOf('.') + 1);
            string kind = item.Kind == ProviderKind.DevelopmentSimulation ? "Sim" : "Prod";
            _diagnosticStats = $"{page}/{_providers.Length}   {contract}";
            return $"{kind}   {item.Id}";
        }

        private string NextModule()
        {
            if (_modules == null) return "Registry unavailable";
            var active = _modules.GetRegisteredModuleIds();
            var inactive = _modules.GetDeactivatedModuleIds();
            int total = active.Count + inactive.Count;
            int page = _page;
            _page = (_page + 1) % (total + 1);
            if (page == 0)
            {
                var ad = _modules.QueryCapability<IRewardedAdService>();
                return $"Modules {active.Count}   Off {inactive.Count}   Ad gate {ad.State}";
            }
            int index = page - 1;
            string id = index < active.Count ? active[index] : inactive[index - active.Count];
            return $"{page}/{total}   {id}   {_modules.GetModuleState(id)}";
        }

        // Real server time goes to the game clock only. Never use the panel's simulated time as an anchor.
        public async UniTask<string> SyncAsync(CancellationToken ct)
        {
            _diagnosticStats = null;
            if (_commands == null) return Unavailable;
            if (_bff == null) return "BFF off. Set ORBIT_BFF_PORT for export.";
            if (_pending != null) return "BFF time pending";
            using var pending = CancellationTokenSource.CreateLinkedTokenSource(ct);
            _pending = pending;
            try
            {
                var result = await _bff.FetchServerTimeUtcMsAsync(pending.Token);
                if (pending.IsCancellationRequested) return null;
                if (!result.HasValue) return $"BFF unavailable. Game: {_gameClock.TrustState}";
                if (_gameClock.TrustState != ClockTrustState.ServerAnchored ||
                    _gameClock.LastServerAnchorUtcMs != result.Value) return "BFF game clock mismatch";
                return $"Game: ServerAnchored {result.Value} ms";
            }
            catch (OperationCanceledException) when (pending.IsCancellationRequested) { return null; }
            finally { if (ReferenceEquals(pending, _pending)) _pending = null; }
        }

        public void Dispose()
        {
            var pending = _pending;
            _pending = null;
            pending?.Cancel();
            _owner?.Dispose();
            _owner = null;
            _faults?.Dispose();
        }
    }
}

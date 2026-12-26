using Game.Features.Duel.Contracts;
using HCGF.Contracts.Lifecycle;
using HCGF.Contracts.Analytics;
using HCGF.Contracts.Platform;
using System;
using System.Buffers;
using System.Buffers.Binary;
using System.Threading;
using Cysharp.Threading.Tasks;
using Game.Core;
using Game.Core.Configs.Generated;
using HCGF.Contracts.CloudSave;
using HCGF.Contracts.Config;
using HCGF.Contracts.Economy;
using HCGF.Contracts.Monetization;
using HCGF.Contracts.Privacy;
using HCGF.Contracts.Save;
using HCGF.Contracts.UI;
using HCGF.Kernel.Identity;
using HCGF.Kernel.Results;
using R3;

namespace Game.Features.OrbitMerge
{
    [HCGF.Contracts.Modules.Preserve]
    public sealed class OrbitPreferences : ISaveableModel
    {
        public string SaveKey => "game.orbitmerge.prefs";
        public int SchemaVersion => 1;
        public SaveBucket Bucket => SaveBucket.Prefs;
        public string Language { get; private set; } = "en";

        public void Toggle(ISaveBatch batch)
        {
            if (batch.Bucket != Bucket) throw new InvalidOperationException("Expected device preferences.");
            batch.MarkDirty(this);
            Language = Language == "en" ? "zh-CN" : "en";
        }

        public void ResetToDefault() => Language = "en";
        public void Serialize(IBufferWriter<byte> writer) =>
            SaveBinaryIO.WriteInt32(writer, Language == "zh-CN" ? 1 : 0);

        public void Deserialize(ReadOnlySpan<byte> bytes, int schemaVersion)
        {
            int offset = 0;
            Language = SaveBinaryIO.TryReadInt32(bytes, ref offset, out var code) && code == 1 ? "zh-CN" : "en";
        }
    }

    [HCGF.Contracts.Modules.Preserve]
    public sealed class OrbitMergeSaveModel : ISaveableModel
    {
        public const string Key = "game.orbitmerge.board";
        public string SaveKey => Key;
        public int SchemaVersion => 1;
        public SaveBucket Bucket => SaveBucket.HotProgress;

        public int Score { get; private set; }
        public int TotalMerges { get; private set; }
        public int[] Cells { get; } = new int[OrbitMergeBoard.CellCount];

        public void SaveFrom(ISaveBatch batch, OrbitMergeBoard board)
        {
            if (batch == null || batch.Bucket != SaveBucket.HotProgress)
                throw new InvalidOperationException("OrbitMergeSaveModel requires HotProgress batch.");
            batch.MarkDirty(this);
            Score = board.Score;
            TotalMerges = board.TotalMerges;
            for (var i = 0; i < OrbitMergeBoard.CellCount; i++)
                Cells[i] = board.GetCell(i);
        }

        public void ResetToDefault()
        {
            Score = 0;
            TotalMerges = 0;
            Array.Clear(Cells, 0, Cells.Length);
        }

        public void Serialize(IBufferWriter<byte> w)
        {
            SaveBinaryIO.WriteInt32(w, Score);
            SaveBinaryIO.WriteInt32(w, TotalMerges);
            for (var i = 0; i < OrbitMergeBoard.CellCount; i++)
                SaveBinaryIO.WriteInt32(w, Cells[i]);
        }

        public void Deserialize(ReadOnlySpan<byte> p, int schemaVersion)
        {
            ResetToDefault();
            var off = 0;
            if (SaveBinaryIO.TryReadInt32(p, ref off, out var s)) Score = s;
            if (SaveBinaryIO.TryReadInt32(p, ref off, out var m)) TotalMerges = m;
            for (var i = 0; i < OrbitMergeBoard.CellCount; i++)
                if (SaveBinaryIO.TryReadInt32(p, ref off, out var c)) Cells[i] = c;
        }
    }

    // v1 represents the deterministic Merge Pair rules. Never import account balances here.
    public static class OrbitBoardCheckpoint
    {
        private const int Size = 12 + 4 * OrbitMergeBoard.CellCount;
        private const int MaxMoves = 8192;

        public static string Encode(OrbitMergeBoard board)
        {
            var bytes = new byte[Size];
            bytes[0] = (byte)'O';
            bytes[1] = (byte)'M';
            bytes[2] = 1;
            void Put(int offset, int value) => BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(offset), value);
            Put(4, board.Score);
            Put(8, board.TotalMerges);
            for (int i = 0; i < OrbitMergeBoard.CellCount; i++) Put(12 + 4 * i, board.GetCell(i));
            return Convert.ToBase64String(bytes);
        }

        public static bool TryRead(string payload, out OrbitMergeBoard checkpoint)
        {
            checkpoint = null;
            if (payload == null || payload.Length != ((Size + 2) / 3) * 4) return false;
            byte[] bytes;
            try { bytes = Convert.FromBase64String(payload); }
            catch (FormatException) { return false; }
            if (bytes.Length != Size || bytes[0] != 'O' || bytes[1] != 'M' || bytes[2] != 1 || bytes[3] != 0)
                return false;
            int count = BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(8));
            if (count < 0 || count > MaxMoves) return false;
            var replay = new OrbitMergeBoard();
            for (int step = 0; step < count; step++)
            {
                // A no-pair tap spawns a tile without advancing the merge counter.
                int remaining = OrbitMergeBoard.CellCount;
                while (!replay.TryMergeFirstMatchingPair(out _, out _))
                    if (--remaining == 0) return false;
            }
            if (Encode(replay) != payload) return false;
            checkpoint = replay;
            return true;
        }
    }

    public interface IForgeTurn : IDisposable
    {
        bool Busy { get; }
        void Cancel();
        UniTask<string> PlayAsync(ForgeRound round, Action<string> render, CancellationToken ct);
    }

    public interface ITrailStage
    {
        bool Loaded { get; }
        bool Busy { get; }
        string MarkerStats { get; }
        void Mark(int tile);
        void Trim();
        TrailRound CreateRound();
        UniTask<string> SlideAsync(CancellationToken ct);
        UniTask<string> OpenAsync(bool abort, CancellationToken ct);
        UniTask<string> CloseAsync();
    }

    public interface IVaultLab
    {
        string Stats { get; }
        string Tap(int index);
    }

    public interface IRailLab : IDisposable
    {
        string Open();
        string Stats { get; }
        int Cell(int index);
        string Tap(int index);
    }

    public interface ISessionLab : IDisposable
    {
        string Open();
        string Stats { get; }
        string Tap(int index);
    }

    public interface IEventLab : IDisposable
    {
        string Open();
        string Stats { get; }
        string Tap(int index);
    }

    public interface IAdLab : IDisposable
    {
        string Open();
        string Stats { get; }
        UniTask<string> TapAsync(int index, CancellationToken ct);
    }

    public interface IOrderLab : IDisposable
    {
        UniTask RecoverOnBootAsync(CancellationToken ct);
        string Open();
        string Stats { get; }
        UniTask<string> TapAsync(int index, CancellationToken ct);
    }

    public interface IDebugLab : IDisposable
    {
        string Open();
        UniTask<string> SyncAsync(CancellationToken ct);
        string Stats { get; }
        string Tap(int index);
    }

    public interface ISaveLab : IDisposable
    {
        UniTask<string> RaceAsync(CancellationToken ct);
        UniTask<string> MoveAsync(bool cloud, CancellationToken ct);
        string Stats { get; }
        string Tap(int index);
    }

    public enum PreferenceAction { Vibration, Strength, Inbox, News, QueueEvent, FlushEvents }

    public readonly struct OrbitMergeHudState
    {
        public bool Vibrate { get; }
        public HapticStrength Strength { get; }
        public int Inbox { get; }
        public int News { get; }
        public int Unread { get; }
        public string Title { get; }
        public int Score { get; }
        public int TargetScore { get; }
        public long Coins { get; }
        public long PaidGems { get; }
        public bool HasNoAds { get; }
        public bool ConsentGranted { get; }
        public bool CanUndo { get; }
        public string Language { get; }
        public string Status { get; }
        public BoardMode Mode { get; }
        public bool BeaconPaused { get; }
        public bool Finished { get; }
        public bool PrismWon { get; }
        public int PrismStage { get; }
        public string RoundStats { get; }
        public int[] Cells { get; }

        public OrbitMergeHudState(
            string title, int score, int targetScore, long coins, long paidGems,
            bool hasNoAds, bool consentGranted, bool canUndo, string language, string status, int[] cells,
            BoardMode mode, bool beaconPaused, bool finished, bool prismWon, int prismStage, string roundStats,
            bool vibrate, HapticStrength strength, int inbox, int news, int unread)
        {
            Vibrate = vibrate;
            Strength = strength;
            Inbox = inbox;
            News = news;
            Unread = unread;
            Title = title;
            Score = score;
            TargetScore = targetScore;
            Coins = coins;
            PaidGems = paidGems;
            HasNoAds = hasNoAds;
            ConsentGranted = consentGranted;
            CanUndo = canUndo;
            Language = language;
            Status = status;
            Cells = cells;
            Mode = mode;
            BeaconPaused = beaconPaused;
            Finished = finished;
            PrismWon = prismWon;
            PrismStage = prismStage;
            RoundStats = roundStats;
        }
    }

    /// <summary>
    /// L1 Flagship UseCase depending strictly on Game.Core + HCGF.Contracts (zero Runtime/VContainer/Monetization/Online concrete types).
    /// Exposes an R3 ReadOnlyReactiveProperty&lt;OrbitMergeHudState&gt; for Passive MVP UI projection.
    /// </summary>
    public sealed class OrbitMergeUseCase : IDisposable
    {
        private readonly OrbitMergeBoard _board = new OrbitMergeBoard();
        private readonly OrbitMergeSaveModel _saveModel;
        private readonly OrbitPreferences _prefs;
        private readonly IAnalyticsService _analytics;
        private readonly Action<bool> _setOffline;
        private readonly Func<int> _redacted;
        private readonly ISaveService _save;
        private readonly ILocalClaimLedger _claims;
        private readonly IRewardFulfillmentPort _fulfillment;
        private readonly IEconomyQueryPort _economy;
        private readonly IEntitlementQuery _entitlements;
        private readonly IConfigService _config;
        private readonly ILocalizationService _loc;
        private readonly IConsentService _consent;
        private readonly IAdService _ads;
        private readonly IPurchaseService _purchases;
        private readonly ICloudSaveService _cloud;
        private readonly IRedDotService _redDots;
        private readonly Action<string> _showToast;
        private readonly IRailLab _rail;
        private readonly ISessionLab _sessions;
        private readonly IEventLab _eventsLab;
        private readonly SummitPanel _summit;
        private readonly IOrderLab _orderLab;
        private readonly IAdLab _adLab;
        private readonly IDebugLab _debugLab;
        private readonly ReactiveProperty<OrbitMergeHudState> _hudState;
        private string _status = "Ready";

        public ReadOnlyReactiveProperty<OrbitMergeHudState> HudState => _hudState;
        public OrbitMergeBoard Board => _board;

        public OrbitMergeUseCase(
            OrbitMergeSaveModel saveModel,
            OrbitPreferences prefs,
            ISaveService save,
            ILocalClaimLedger claims,
            IRewardFulfillmentPort fulfillment,
            IEconomyQueryPort economy,
            IEntitlementQuery entitlements,
            IConfigService config,
            ILocalizationService loc,
            IConsentService consent,
            IAdService ads,
            IPurchaseService purchases,
            ICloudSaveService cloud,
            IRedDotService redDots,
            IHapticsService haptics,
            IMoveHistory moves,
            ISnakeBody body,
            ISaveLab lab,
            IVaultLab vault,
            DevicePanel device,
            ITrailStage trail, IMemoryPressureService pressure,
            Func<IForgeTurn> createTurn,
            IBeaconSession beacon,
            IEventBus events,
            LiveOpsPanel live,
            SoundPanel sound,
            ConfigPanel tuning,
            IAnalyticsService analytics,
            Action<bool> setOffline,
            Func<int> redacted,
            Action<string> showToast,
            IDebugLab debugLab, IAdLab adLab, IOrderLab orderLab, SummitPanel summit, IEventLab eventsLab, ISessionLab sessions, IRailLab rail,
            Func<IDuelRound> createDuel)
        {
            _prefs = prefs ?? throw new ArgumentNullException(nameof(prefs));
            _saveModel = saveModel ?? throw new ArgumentNullException(nameof(saveModel));
            _save = save ?? throw new ArgumentNullException(nameof(save));
            _claims = claims ?? throw new ArgumentNullException(nameof(claims));
            _fulfillment = fulfillment;
            _economy = economy;
            _entitlements = entitlements;
            _config = config;
            _loc = loc;
            _consent = consent;
            _ads = ads;
            _purchases = purchases;
            _cloud = cloud;
            _redDots = redDots;
            _haptics = haptics;
            _moves = moves;
            _body = body;
            _lab = lab;
            _vault = vault;
            _trailStage = trail;
            _pressure = pressure;
            _createTurn = createTurn;
            _beacon = beacon;
            _pauseSubscription = events.Subscribe<AppPauseEvent>(evt =>
            {
                if (evt.IsPaused) _turn?.Cancel();
                if (evt.IsPaused && !_beacon.Paused) _beacon.TogglePause();
            });
            _live = live;
            _sound = sound;
            _tuning = tuning;
            _analytics = analytics;
            _setOffline = setOffline;
            _redacted = redacted;
            _showToast = showToast;

            _hudState = new ReactiveProperty<OrbitMergeHudState>(BuildSnapshot());
            _device = device;
            _debugLab = debugLab;
            _adLab = adLab;
            _orderLab = orderLab;
            _summit = summit;
            _rail = rail;
            _createDuel = createDuel ?? throw new ArgumentNullException(nameof(createDuel));
            _sessions = sessions;
            _eventsLab = eventsLab;
        }

        public void HydrateFromSave()
        {
            _loc.SetLanguage(_prefs.Language);
            var hasSaved = _saveModel.Score > 0 || _saveModel.TotalMerges > 0;
            if (hasSaved)
                _board.LoadState(_saveModel.Score, _saveModel.TotalMerges, _saveModel.Cells);
            else
                _board.ResetSeed();
            _redDots.SetCount("home/inbox", 2);
            _redDots.SetCount("home/news", 1);
            PublishState("Loaded");
        }

        private readonly IHapticsService _haptics;
        private BoardMode _mode;
        private readonly LiveOpsPanel _live;
        private readonly SoundPanel _sound;
        private readonly ConfigPanel _tuning;
        private readonly IMoveHistory _moves;
        private MeteorDefense _meteor;
        private readonly ISnakeBody _body;
        private readonly Func<IForgeTurn> _createTurn;
        private IForgeTurn _turn;
        private ForgeRound _forge;
        private SnakeRound _snake;
        private readonly ISaveLab _lab;
        private readonly DevicePanel _device;
        private readonly IVaultLab _vault;
        private bool _vaultStarted;
        private readonly ITrailStage _trailStage;
        private readonly IMemoryPressureService _pressure;
        private TrailRound _trail;
        private int _trailVersion;
        private readonly IBeaconSession _beacon;
        private readonly IDisposable _pauseSubscription;
        private bool _winRecorded;
        private int _sector = 1;
        private CargoRound _cargo;
        private int _stage = 1;

        public void UndoAction()
        {
            if (_mode == BoardMode.Beacon) _beacon.TogglePause();
            else if (_mode == BoardMode.Merge) UndoLastMerge();
            else if (_cargo != null && _moves.Undo()) PublishState("Move undone.");
        }

        public void RedoAction()
        {
            if (_cargo != null && _moves.Redo()) PublishState(_cargo.Finished ? "Delivered!" : "Move restored.");
        }
        private PrismRound _prism;
        private string _buzz;
        private PulseRound _pulse;
        private readonly Func<IDuelRound> _createDuel;
        private IDuelRound _duel;
        private MemoryPairs _memory;
        private SwitchGrid _lights;
        private int _level = 1;
        private ulong _deal;

        public BoardMode CurrentMode => _mode;

        public void RefreshWallet() => PublishState(_status);

        public void PrepareSampleMenu()
        {
            if (_mode == BoardMode.Beacon && !_beacon.Paused) _beacon.TogglePause();
        }

        public void NavigateToSample(BoardMode mode)
        {
            // Legacy mode buttons toggle back to Merge. Library routes are absolute.
            if (_mode != mode) SelectMode(mode);
        }

        public void SelectMode(BoardMode mode)
        {
            if (mode == BoardMode.Meteor && _mode != BoardMode.Meteor && _tuning.Stopped)
            {
                PublishState("Meteor disabled. Open Config Lab and tap Allow.");
                return;
            }
            _screenRevision++;
            if (_mode == BoardMode.Trail) LeaveTrail();
            if (_mode == BoardMode.Device) _device.Close();
            if (_mode == BoardMode.Config) _tuning.CancelFetch();
            if (_mode == BoardMode.DebugLab) _debugLab.Dispose();
            if (_mode == BoardMode.Rail) _rail.Dispose();
            if (_mode == BoardMode.SessionLab) _sessions.Dispose();
            if (_mode == BoardMode.EventLab) _eventsLab.Dispose();
            if (_mode == BoardMode.Summit) _summit.Dispose();
            if (_mode == BoardMode.OrderLab) _orderLab.Dispose();
            if (_mode == BoardMode.AdLab) _adLab.Dispose();
            StopForge();
            _beacon.Stop();
            _mode = mode == _mode ? BoardMode.Merge : mode;
            _prism = null;
            _pulse = null;
            _duel = null;
            _memory = null;
            _lights = null;
            _meteor = null;
            _snake = null;
            _body.Clear();
            _cargo = null;
            _moves.Clear();
            if (_mode == BoardMode.Merge) PublishState("Back to Orbit Merge");
            else StartRound();
        }

        private void StartRound()
        {
            _winRecorded = false;
            switch (_mode)
            {
                case BoardMode.Forge:
                    int stage = _forge?.Won == true ? _forge.Stage % 3 + 1 : _forge?.Stage ?? 1;
                    StopForge();
                    _turn = _createTurn();
                    _forge = new ForgeRound(stage);
                    PublishState("Pick three skills, then Fight. Block incoming hits.");
                    break;
                case BoardMode.Beacon:
                    _beacon.Start(PublishState);
                    break;
                case BoardMode.Snake:
                    _snake = new SnakeRound(_body);
                    PublishState("Tap next to H. Eat five F. Avoid your body.");
                    break;
                case BoardMode.Trail:
                    if (_trail != null) _trail = _trailStage.CreateRound();
                    PublishState(_trail != null ? "Cover every dot, then reach EXIT." : "Load: Trail. Abort: cancel. Slide: new scene.");
                    break;
                case BoardMode.Device:
                    PublishState("Tap 1 to 8. Record: silent, 30s, no share.");
                    break;
                case BoardMode.Vault:
                    PublishState(_vaultStarted ? "Simulated balances. Reset starts fresh." : _vault.Tap(0));
                    _vaultStarted = true;
                    break;
                case BoardMode.Rail:
                    PublishState(_rail.Open());
                    break;
                case BoardMode.SessionLab:
                    PublishState(_sessions.Open());
                    break;
                case BoardMode.EventLab:
                    PublishState(_eventsLab.Open());
                    break;
                case BoardMode.Summit:
                    PublishState(_summit.Open());
                    break;
                case BoardMode.OrderLab:
                    PublishState(_orderLab.Open());
                    break;
                case BoardMode.AdLab:
                    PublishState(_adLab.Open());
                    break;
                case BoardMode.DebugLab:
                    PublishState(_debugLab.Open());
                    break;
                case BoardMode.SaveLab:
                    PublishState("Local slots. Race tests two cloud clients.");
                    break;
                case BoardMode.Config:
                    PublishState("Fetch uses local Go. Grid payloads simulate.");
                    break;
                case BoardMode.Sound:
                    PublishState("Warm, Loop or Pop. Drop stops and releases all.");
                    break;
                case BoardMode.Live:
                    PublishState("Win or tap +Run twice. Claim Quest, Pass and Prize.");
                    break;
                case BoardMode.Meteor:
                    if (_meteor?.Won == true) _sector = _sector % 4 + 1;
                    _meteor = new MeteorDefense(_sector, _tuning.Interval);
                    _tuning.RecordStart(_sector);
                    PublishState($"Fire from the bottom. Drop every {_meteor.Interval} shots.");
                    break;
                case BoardMode.Cargo:
                    if (_cargo?.Finished == true) _stage = _stage == 1 ? 2 : 1;
                    _cargo = new CargoRound(_moves, _stage);
                    PublishState("Tap next to P. Push B onto D. # is a wall.");
                    break;
                case BoardMode.Prism:
                    _prism = new PrismRound(_prism?.Won == true ? _prism.Stage % 3 + 1 : _prism?.Stage ?? 1);
                    _buzz = "Buzz -";
                    PublishState(_prism.Stage == 3 ? "Bounce 8 times. Use one mirror twice!" : "Rotate mirrors. Fire goes right. Collect * then X.");
                    break;
                case BoardMode.Pulse:
                    _pulse = new PulseRound(_pulse?.Won == true ? _pulse.Stage % 3 + 1 : _pulse?.Stage ?? 1);
                    PublishState("Tap to subtract 1. Zero hits four neighbors.");
                    break;
                case BoardMode.Duel:
                    _duel = _createDuel();
                    PublishState(_duel.Status);
                    break;
                case BoardMode.Memory:
                    _memory = new MemoryPairs(++_deal);
                    PublishState("Find all eight pairs. Tap another card after a miss.");
                    break;
                case BoardMode.Lights:
                    if (_lights?.Finished == true) _level++;
                    _lights = new SwitchGrid(_level);
                    PublishState("Switch off every light. Each tap flips a cross.");
                    break;
            }
        }

        private void LeaveTrail()
        {
            _trailVersion++;
            _trail = null;
            _trailStage.CloseAsync().Forget();
        }

        private async UniTask TrailAsync(int index, CancellationToken ct)
        {
            if (_trailStage.Busy) { PublishState("Scene transition in progress."); return; }
            if (_trail != null && index != 16)
            {
                if (index == 17)
                {
                    _trailStage.Trim();
                    PublishState("Idle markers trimmed. Active trail kept.");
                    return;
                }
                if (_trail.Won) return;
                var previous = _trail.Head;
                var move = _trail.Step(index);
                if (_trail.Head != previous) _trailStage.Mark(previous);
                if (_trail.Won && !_winRecorded)
                {
                    _winRecorded = true;
                    move = "Win! " + _live.RecordRun();
                    _haptics.Play(HapticIntensity.Success);
                }
                PublishState(move);
                return;
            }
            if (index == 2)
            {
                int request = _trailVersion;
                PublishState("Opening Slide...");
                string message = await _trailStage.SlideAsync(ct);
                if (message != null && request == _trailVersion && !ct.IsCancellationRequested) PublishState(message);
                return;
            }
            if (index != 0 && index != 1 && index != 16) return;
            int version = _trailVersion;
            PublishState(index == 16 ? "Unloading..." : "Loading...");
            string result = index == 16 ? await _trailStage.CloseAsync() : await _trailStage.OpenAsync(index == 1, ct);
            if (version != _trailVersion || ct.IsCancellationRequested) return;
            if (!_trailStage.Loaded) _trail = null;
            else if (_trail == null)
            {
                _trail = _trailStage.CreateRound();
                _winRecorded = false;
            }
            PublishState(result);
        }

        private void StopForge()
        {
            var old = _turn;
            _turn = null;
            _forge = null;
            old?.Dispose();
        }

        private async UniTask ForgeAsync(int index, CancellationToken ct)
        {
            var turn = _turn;
            var round = _forge;
            if (round.Finished) return;
            if (index == 15) { turn.Cancel(); return; }
            if (turn.Busy) return;
            if (index == 14)
            {
                if (round.Count != 3) { PublishState("Fill all three slots."); return; }
                string report = await turn.PlayAsync(round, PublishState, ct);
                if (_turn != turn || ct.IsCancellationRequested) return;
                if (round.Won && !_winRecorded)
                {
                    _winRecorded = true;
                    report = "Win! " + _live.RecordRun();
                    _haptics.Play(HapticIntensity.Success);
                }
                PublishState(report);
                return;
            }
            if (index == 12) round.Back();
            else if (index == 13) round.Clear();
            else if (index >= 8 && index <= 11) round.Add((ForgeMove)(index - 7));
            else return;
            PublishState(round.Count == 3 ? "Fight to play. Back edits the last slot." :
                "Charge +2 energy. Cut costs 1. Fire costs 3.");
        }

        public async UniTask TapAsync(int index, CancellationToken ct)
        {
            if (index == 18 && (_mode == BoardMode.Sound || _mode == BoardMode.Trail))
            {
                var mode = _mode;
                var generation = _trailVersion;
                await _pressure.TrimMemoryAsync(1, ct);
                if (mode == _mode && generation == _trailVersion && !ct.IsCancellationRequested)
                    PublishState("Low memory simulated. Check pool or cache.");
                return;
            }
            if (_mode == BoardMode.Trail) { await TrailAsync(index, ct); return; }
            if (_mode == BoardMode.Device)
            {
                var result = await _device.TapAsync(index, ct);
                if (result != null && !ct.IsCancellationRequested && _mode == BoardMode.Device) PublishState(result);
                return;
            }
            if (_mode == BoardMode.Rail) { PublishState(_rail.Tap(index)); return; }
            if (_mode == BoardMode.SessionLab) { PublishState(_sessions.Tap(index)); return; }
            if (_mode == BoardMode.EventLab) { PublishState(_eventsLab.Tap(index)); return; }
            if (_mode == BoardMode.Summit)
            {
                var climb = await _summit.TapAsync(index, ct);
                if (climb != null && !ct.IsCancellationRequested && _mode == BoardMode.Summit) PublishState(climb);
                return;
            }
            if (_mode == BoardMode.OrderLab)
            {
                PublishState("Checking order...");
                var orderMessage = await _orderLab.TapAsync(index, ct);
                if (orderMessage != null && !ct.IsCancellationRequested && _mode == BoardMode.OrderLab) PublishState(orderMessage);
                return;
            }
            if (_mode == BoardMode.AdLab)
            {
                if (index == 7) PublishState("Waiting for ad close...");
                var adMessage = await _adLab.TapAsync(index, ct);
                if (adMessage != null && !ct.IsCancellationRequested && _mode == BoardMode.AdLab) PublishState(adMessage);
                return;
            }
            if (_mode == BoardMode.Vault) { PublishState(_vault.Tap(index)); return; }
            if (_forge != null) { await ForgeAsync(index, ct); return; }
            if (_mode == BoardMode.DebugLab)
            {
                if (index != 14) PublishState(_debugLab.Tap(index));
                else
                {
                    PublishState("Requesting BFF time...");
                    var status = await _debugLab.SyncAsync(ct);
                    if (status != null && !ct.IsCancellationRequested && _mode == BoardMode.DebugLab)
                        PublishState(status);
                }
                return;
            }
            if (_mode == BoardMode.SaveLab)
            {
                if (index == 19) await RestoreBoardAsync(ct);
                else if (index == 18)
                {
                    PublishState("Checking archive...");
                    var status = await _lab.RaceAsync(ct);
                    if (!ct.IsCancellationRequested && _mode == BoardMode.SaveLab) PublishState(status);
                }
                else if (index == 16 || index == 17)
                {
                    PublishState("Checking guest migration...");
                    var result = await _lab.MoveAsync(index == 17, ct);
                    if (!ct.IsCancellationRequested && _mode == BoardMode.SaveLab) PublishState(result);
                }
                else PublishState(_lab.Tap(index));
                return;
            }
            if (_mode == BoardMode.Config)
            {
                _tuning.CancelFetch();
                if (index == 16 || index == 17)
                {
                    PublishState("Fetching Meteor config...");
                    var result = await _tuning.FetchAsync(index == 17, ct);
                    if (result != null && _mode == BoardMode.Config && !ct.IsCancellationRequested) PublishState(result);
                }
                else if (index == 15) SelectMode(BoardMode.Meteor);
                else PublishState(_tuning.Tap(index));
                return;
            }
            if (_mode == BoardMode.Sound)
            {
                var status = await _sound.TapAsync(index, ct);
                if (!ct.IsCancellationRequested && _mode == BoardMode.Sound) PublishState(status);
                return;
            }
            if (_mode != BoardMode.Live) { PlayCell(index); return; }
            if (index == 15) { SelectMode(BoardMode.Snake); return; }
            var message = await _live.TapAsync(index, ct);
            if (!ct.IsCancellationRequested && _mode == BoardMode.Live) PublishState(message);
        }

        public void PlayCell(int index)
        {
            string message;
            if (_mode == BoardMode.Beacon)
            {
                if (!_beacon.Tap(index)) return;
                message = _status;
            }
            else if (_prism != null)
            {
                if (index != 0)
                {
                    if (_prism.Rotate(index)) PublishState("Mirror turned. Tap Fire to launch.");
                    return;
                }
                if (!_prism.Fire()) return;
                // The most important feedback goes first. Same-frame bounces share the cooldown.
                var diagnostics = _haptics as IHapticsDiagnostics;
                var before = diagnostics?.PlayedCount;
                _haptics.Play(_prism.Won ? HapticIntensity.Success :
                    _prism.Finished ? HapticIntensity.Failure : HapticIntensity.Medium);
                for (int i = 0; i < _prism.Bounces; i++) _haptics.Play(HapticIntensity.Light);
                _buzz = before.HasValue ? $"Buzz {diagnostics.PlayedCount - before.Value}/{1 + _prism.Bounces}" : "Buzz N/A";
                message = _prism.Won ? "Beam complete!" : _prism.Finished ? "Out of shots. Retry." : "Miss. Adjust mirrors and fire again.";
            }
            else if (_pulse != null)
            {
                if (!_pulse.Tap(index)) return;
                message = _pulse.Won ? "Cleared!" : _pulse.Finished ? "Out of shots!" : "Chain " + _pulse.Chain;
                if (_pulse.RecentCount > 0)
                {
                    message += " Last:";
                    for (var i = 0; i < _pulse.RecentCount; i++) message += " " + (_pulse.Recent(i) + 1);
                    if (_pulse.Dropped > 0) message += " (+" + _pulse.Dropped + " earlier)";
                }
            }
            else if (_snake != null && _snake.Step(index))
                message = _snake.Won ? "Feast complete!" : _snake.Finished ? "Collision! Try again." : "Move H one step toward F.";
            else if (_meteor != null && _meteor.Fire(index))
                message = _meteor.Won ? "Sector clear!" : _meteor.Finished ? "Impact! Retry this sector." :
                    "Numbers show hits left. Fire in the same lane.";
            else if (_cargo != null && _cargo.Move(index))
                message = _cargo.Finished ? "Delivered!" : "Push B onto D. Undo to escape a dead end.";
            else if (_memory != null && _memory.Flip(index))
                message = _memory.Finished ? "All pairs found!" : "Match two letters.";
            else if (_lights != null && _lights.Press(index))
                message = _lights.Finished ? "All lights off!" : "Tap a tile to flip it and its neighbors.";
            else if (_duel != null && _duel.Play(index))
                message = _duel.Status;
            else return;
            var won = _prism?.Won == true || _pulse?.Won == true || _beacon.Round?.Won == true || _snake?.Won == true || _meteor?.Won == true || _cargo?.Finished == true || _memory?.Finished == true ||
                _lights?.Finished == true || _duel?.Won == true;
            if (won && !_winRecorded)
            {
                _winRecorded = true;
                _live.RecordRun();
            }
            if (_mode != BoardMode.Beacon) PublishState(message);
            if (_prism != null) return;
            _haptics.Play(won ? HapticIntensity.Success : _pulse?.Finished == true ? HapticIntensity.Failure :
                _pulse?.Chain >= 4 ? HapticIntensity.Heavy : HapticIntensity.Light);
        }

        public void PrimaryAction()
        {
            if ((_mode == BoardMode.Trail && _trail == null) || _mode == BoardMode.Device || _mode == BoardMode.Vault || _mode == BoardMode.Rail || _mode == BoardMode.SessionLab || _mode == BoardMode.EventLab || _mode == BoardMode.Summit || _mode == BoardMode.OrderLab || _mode == BoardMode.AdLab || _mode == BoardMode.DebugLab || _mode == BoardMode.SaveLab || _mode == BoardMode.Live || _mode == BoardMode.Sound || _mode == BoardMode.Config) SelectMode(_mode);
            else if (_mode == BoardMode.Merge) MergePair();
            else StartRound();
        }

        public bool MergePair()
        {
            if (!_board.TryMergeFirstMatchingPair(out var tier, out var pts))
            {
                PublishState("No matching pair — spawned new tile");
                return false;
            }

            // Undo rewinds the board, never the wallet. Replay the same claim at the same depth.
            var opId = OperationId.Compose("merge", _board.TotalMerges.ToString(System.Globalization.CultureInfo.InvariantCulture));
            bool rewarded;
            bool committed;
            using (var batch = _save.BeginBatch(SaveBucket.HotProgress))
            {
                _saveModel.SaveFrom(batch, _board);
                rewarded = _claims.TryReserveOnce(batch, opId);
                var prepared = !rewarded || (_fulfillment != null &&
                    _fulfillment.PrepareGrantLocal(batch, RewardSpec.Local("coins", pts), "merge:t" + tier, opId).Succeeded);
                committed = prepared && _save.Commit(batch).Succeeded;
            }
            if (!committed)
            {
                _board.TryUndo();
                PublishState("Could not save merge");
                return false;
            }
            if (rewarded) _showToast?.Invoke($"Merged Tier {tier}! +{pts} Coins");
            PublishState(rewarded ? $"Merged -> Tier {tier} (+{pts} coins)" : $"Merged -> Tier {tier} (already rewarded)");
            return true;
        }

        public bool UndoLastMerge()
        {
            if (!_board.TryUndo())
            {
                PublishState("Nothing to undo");
                return false;
            }
            bool committed;
            using (var batch = _save.BeginBatch(SaveBucket.HotProgress))
            {
                _saveModel.SaveFrom(batch, _board);
                committed = _save.Commit(batch).Succeeded;
            }
            if (!committed)
            {
                HydrateFromSave();
                PublishState("Could not save undo");
                return false;
            }
            PublishState("Undid last merge");
            return true;
        }

        public void ChangePreference(PreferenceAction action)
        {
            switch (action)
            {
                case PreferenceAction.QueueEvent:
                    _setOffline(true);
                    var accepted = _analytics.Track("orbit_example",
                        new AnalyticsProperty("email", "synthetic"), new AnalyticsProperty("mode", _mode.ToString()));
                    PublishState(accepted ? "Queued offline. Tap Flush." : "Event rejected");
                    return;
                case PreferenceAction.FlushEvents:
                    _setOffline(false);
                    var before = _redacted();
                    var flushed = _analytics.FlushBuffered();
                    PublishState($"Local batch: {flushed}   Redacted: {_redacted() - before}");
                    return;
                case PreferenceAction.Vibration:
                    _haptics.Enabled = !_haptics.Enabled;
                    break;
                case PreferenceAction.Strength:
                    _haptics.Strength = (HapticStrength)(((int)_haptics.Strength + 1) % 3);
                    break;
                case PreferenceAction.Inbox:
                case PreferenceAction.News:
                    var path = action == PreferenceAction.Inbox ? "home/inbox" : "home/news";
                    var count = _redDots.GetCount(path);
                    _redDots.SetCount(path, count > 0 ? count - 1 : 1);
                    PublishState($"Home unread: {_redDots.GetCount("home")}   /   Tap an empty inbox to add one.");
                    return;
            }
            _haptics.Play(HapticIntensity.Medium);
            PublishState(_haptics.Enabled ? "Haptics: " + _haptics.Strength : "Haptics off");
        }

        public void ToggleConsent()
        {
            if (!_consent.AllowsThirdPartySdks) GrantPrivacyConsent(false);
            else
            {
                _consent.ApplyDecision(ConsentState.Denied);
                PublishState("Consent withdrawn");
            }
        }

        public void GrantPrivacyConsent(bool personalized)
        {
            _consent?.ApplyDecision(personalized ? ConsentState.GrantedPersonalized : ConsentState.GrantedNonPersonalized);
            PublishState(personalized ? "Consent: Personalized" : "Consent: Non-Personalized");
        }

        public async UniTask<OperationResult> WatchRewardedDoubleCoinsAsync(CancellationToken ct = default)
        {
            var opId = OperationId.Compose("rv", Guid.NewGuid().ToString("N"));
            var req = RewardedAdRequest.Single("rv_bonus", opId, "coins", 100, multiplierPercent: 200, extraAmount: 0);
            var res = await _ads.Rewarded.ShowQuotedAsync(req, ct);
            PublishState(res.Succeeded ? "Rewarded Ad +200 Coins!" : $"Rewarded Ad: {res.Status} ({res.Reason})");
            return res;
        }

        public async UniTask<OperationResult> TryInterstitialAsync(CancellationToken ct = default)
        {
            var ctx = new AdPlacementContext("level_end", "inter_end");
            var res = await _ads.Interstitial.TryShowAsync(ctx, ct);
            PublishState(res.Succeeded ? "Interstitial shown" : $"Interstitial suppressed: {res.Reason}");
            return res;
        }

        public async UniTask<OperationResult> BuyNoAdsPackAsync(CancellationToken ct = default)
        {
            if (ct.IsCancellationRequested) return OperationResult.Cancelled();
            if (_entitlements == null) return OperationResult.Unavailable(ErrorCode.NotReady);
            if (_entitlements.HasEntitlement("no_ads"))
            {
                PublishState("No-Ads already owned.");
                return OperationResult.Rejected(new ErrorCode("already_owned"));
            }
            var revision = _screenRevision;
            var res = await _purchases.PurchaseAsync("no_ads_pack", ct);
            if (!ct.IsCancellationRequested && revision == _screenRevision)
                PublishState(res.Succeeded ? "Purchased No-Ads Pack (+100 Paid Gems)!" : $"IAP: {res.Status} ({res.Reason})");
            return res;
        }

        private bool _boardBusy, _cloudBlocked;
        private int _screenRevision;

        private async UniTask RestoreBoardAsync(CancellationToken ct)
        {
            if (_boardBusy || _save.RecoveryRequired || _cloud == null)
            {
                PublishState("Restore unavailable. Check save state.");
                return;
            }
            var revision = _screenRevision;
            var sequence = _save.GetSequence(SaveBucket.HotProgress);
            var before = OrbitBoardCheckpoint.Encode(_board);
            _boardBusy = true;
            try
            {
                PublishState("Reading cloud board...");
                var result = await _cloud.PullAsync(ct);
                // Pull advances the CAS cursor. Do not authorize a push until we adopt this revision.
                if (result.Succeeded) _cloudBlocked = true;
                if (ct.IsCancellationRequested || revision != _screenRevision) return;
                if (!result.Succeeded) { PublishState("Restore: " + result.Reason); return; }
                if (result.Value.Version == 0 && string.IsNullOrEmpty(result.Value.PayloadBase64))
                {
                    _cloudBlocked = false;
                    PublishState("No cloud board. Sync from Merge.");
                    return;
                }
                if (!OrbitBoardCheckpoint.TryRead(result.Value.PayloadBase64, out var remote))
                {
                    PublishState("Invalid or legacy board. No changes.");
                    return;
                }
                if (_save.RecoveryRequired || sequence != _save.GetSequence(SaveBucket.HotProgress) ||
                    before != OrbitBoardCheckpoint.Encode(_board))
                {
                    PublishState("Local save changed. Retry restore.");
                    return;
                }
                if (before == result.Value.PayloadBase64)
                {
                    _cloudBlocked = false;
                    PublishState($"Board matches v{result.Value.Version}.");
                    return;
                }
                if (_board.TotalMerges != 0 || _board.CanUndo || before != OrbitBoardCheckpoint.Encode(new OrbitMergeBoard()))
                {
                    PublishState("Local board differs. Kept both.");
                    return;
                }
                using (var batch = _save.BeginBatch(SaveBucket.HotProgress))
                {
                    _saveModel.SaveFrom(batch, remote);
                    if (!_save.Commit(batch).Succeeded)
                    {
                        PublishState("Board save failed. Check local save.");
                        return;
                    }
                }
                _board.LoadState(_saveModel.Score, _saveModel.TotalMerges, _saveModel.Cells);
                _cloudBlocked = false;
                PublishState($"Restored board v{result.Value.Version}. Score {_board.Score}.");
            }
            finally { _boardBusy = false; }
        }

        public async UniTask<OperationResult<long>> SyncCloudAsync(CancellationToken ct = default)
        {
            var payload = OrbitBoardCheckpoint.Encode(_board);
            if (_boardBusy || _cloudBlocked || _save.RecoveryRequired || !OrbitBoardCheckpoint.TryRead(payload, out _))
            {
                var reason = _boardBusy ? ErrorCode.Busy : _save.RecoveryRequired ? ErrorCode.SaveRecoveryRequired :
                    _cloudBlocked ? new ErrorCode("restore_required") : ErrorCode.InvalidArgument;
                PublishState("Cloud sync: " + reason);
                return OperationResult<long>.Unavailable(reason);
            }
            _boardBusy = true;
            var revision = _screenRevision;
            try
            {
                var res = _cloud != null
                    ? await _cloud.PushWithCasAsync(payload, CloudConflictStrategy.KeepRemote, ct)
                    : OperationResult<long>.Unavailable(ErrorCode.NotReady);
                if (!ct.IsCancellationRequested && revision == _screenRevision)
                    PublishState(res.Succeeded ? $"Cloud synced v{res.Value}" : $"Cloud sync: {res.Reason}");
                return res;
            }
            finally { _boardBusy = false; }
        }

        public void ToggleLanguage()
        {
            using var batch = _save.BeginBatch(SaveBucket.Prefs);
            _prefs.Toggle(batch);
            var result = _save.Commit(batch);
            if (!result.Succeeded)
            {
                PublishState("Language save failed: " + result.Status);
                return;
            }
            _loc.SetLanguage(_prefs.Language);
            PublishState("Language -> " + _prefs.Language);
        }

        private void GrantBonusCoins(string src, long amount)
        {
            var opId = OperationId.Compose(src, Guid.NewGuid().ToString("N"));
            using (var batch = _save.BeginBatch(SaveBucket.HotProgress))
            {
                if (_claims.TryReserveOnce(batch, opId))
                    _fulfillment?.PrepareGrantLocal(batch, RewardSpec.Local("coins", amount), src, opId);
                _save.Commit(batch);
            }
            PublishState($"+{amount} Coins ({src})");
        }

        private void PublishState(string status)
        {
            _status = status;
            _hudState.Value = BuildSnapshot();
        }

        private OrbitMergeHudState BuildSnapshot()
        {
            var targetScore = 100;
            if (_config != null && _config.IsLoaded)
            {
                var levels = _config.Get<LevelConfigTable>();
                if (levels != null && levels.TryGet(1, out var row))
                    targetScore = row.TargetScore;
            }

            var cellsCopy = new int[OrbitMergeBoard.CellCount];
            for (var i = 0; i < OrbitMergeBoard.CellCount; i++)
                cellsCopy[i] = _prism != null ? _prism[i] + (_prism.Lit(i) ? 10 : 0) : _pulse != null ? _pulse[i] :
                    _mode == BoardMode.Rail ? _rail.Cell(i) : _mode == BoardMode.Summit ? _summit.Cell(i) : _mode == BoardMode.Device ? _device.Cell(i) : _mode == BoardMode.Trail ? (_trail?[i] ?? -1) : _forge != null ? (i == 7 ? _forge.Attack : (int)_forge[i - 4]) : _beacon.Round?[i] ?? _snake?[i] ?? _meteor?[i] ?? _cargo?[i] ?? _memory?[i] ?? _lights?[i] ?? _duel?[i] ?? _board.GetCell(i);

            var title = _loc != null ? _loc.Get(LocalizationKeys.item_coins) : "Orbit Merge";
            return new OrbitMergeHudState(
                vibrate: _haptics.Enabled,
                strength: _haptics.Strength,
                inbox: _redDots.GetCount("home/inbox"),
                news: _redDots.GetCount("home/news"),
                unread: _redDots.GetCount("home"),
                title: "Orbit Merge - " + title,
                score: _board.Score,
                targetScore: targetScore,
                coins: _economy != null ? _economy.GetTotal("coins") : 0,
                paidGems: _economy != null ? _economy.GetBalance("gems").Paid : 0,
                hasNoAds: _entitlements != null && _entitlements.HasEntitlement("no_ads"),
                consentGranted: _consent != null && _consent.AllowsThirdPartySdks,
                canUndo: _mode == BoardMode.Trail ? _trail != null : _cargo != null ? _moves.CanUndo : _board.CanUndo,
                language: _loc?.CurrentLanguage ?? "en",
                status: _status,
                cells: cellsCopy,
                mode: _mode,
                beaconPaused: _beacon.Paused,
                prismWon: _prism?.Won == true, prismStage: _prism?.Stage ?? 0,
                finished: _prism?.Finished ?? _pulse?.Finished ?? _trail?.Won ?? _forge?.Finished ?? _beacon.Round?.Finished ?? _snake?.Finished ?? _meteor?.Finished ?? _cargo?.Finished ?? _memory?.Finished ?? _lights?.Finished ?? _duel?.Finished ?? false,
                roundStats: _prism != null ? $"Stage {_prism.Stage}/3   Shots {_prism.Shots}   * {_prism.Collected}/{_prism.Total}   Hits {_prism.Bounces}   {_buzz}" :
                    _pulse != null ? $"Stage {_pulse.Stage}/3   Shots {_pulse.Shots}   Left {_pulse.Left}   Chain {_pulse.Chain}" :
                    _mode == BoardMode.Trail ? (_trail == null ? $"OrbitTrail   Scenes {(_trailStage.Loaded ? 1 : 0)}   {_trailStage.MarkerStats}" :
                        $"Scenes 1   Tiles {_trail.Count}/{_trail.Target}   {_trailStage.MarkerStats}") : _forge != null ? $"Boss {_forge.Stage}/3   HP {_forge.State.Boss}   You {_forge.State.Health}   Energy {_forge.State.Energy}   Block {_forge.State.Shield}" :
                    _mode == BoardMode.Rail ? _rail.Stats : _mode == BoardMode.SessionLab ? _sessions.Stats : _mode == BoardMode.EventLab ? _eventsLab.Stats : _mode == BoardMode.Summit ? _summit.Stats : _mode == BoardMode.OrderLab ? _orderLab.Stats : _mode == BoardMode.AdLab ? _adLab.Stats : _mode == BoardMode.Device ? _device.Stats : _mode == BoardMode.Vault ? _vault.Stats : _mode == BoardMode.DebugLab ? _debugLab.Stats : _mode == BoardMode.SaveLab ? _lab.Stats : _beacon.Round != null ? $"Hits {_beacon.Round.Hits}/8   Lives {_beacon.Round.Lives}   {(_beacon.Paused ? "Paused" : _beacon.Round.Finished ? "End" : _beacon.Round.Deadline.ToString("0.##") + "s / tap")}" :
                    _mode == BoardMode.Config ? _tuning.Stats : _mode == BoardMode.Sound ? _sound.Stats : _mode == BoardMode.Live ? _live.Stats :
                    _snake != null ? $"Fruit {_snake.Eaten}/5     Length {_body.Length}     Reused {_body.Reused}" :
                    _meteor != null ? $"Sector {_sector}/4    Cleared {_meteor.Destroyed}/8    Drop in {_meteor.UntilDrop}" :
                    _cargo != null ? $"Dock {_stage}/2     Steps: {_cargo.Steps}     Redo: {(_moves.CanRedo ? "yes" : "no")}" :
                    _memory != null ? $"Pairs: {_memory.Pairs}/8     Attempts: {_memory.Attempts}" :
                    _lights != null ? $"Level {_level}     Moves: {_lights.Moves}" : string.Empty);
        }

        public void Dispose()
        {
            _body.Clear();
            _pauseSubscription.Dispose();
            if (_mode == BoardMode.Trail) LeaveTrail();
            StopForge();
            _beacon.Stop();
            _sound.Dispose();
            _device.Close();
            _tuning.CancelFetch();
            _debugLab.Dispose();
            _rail.Dispose();
            _sessions.Dispose();
            _eventsLab.Dispose();
            _summit.Dispose();
            _orderLab.Dispose();
            _adLab.Dispose();
            _hudState.Dispose();
        }
    }
}

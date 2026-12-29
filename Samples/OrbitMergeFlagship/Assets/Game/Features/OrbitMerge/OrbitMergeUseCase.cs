using Game.Features.Stages.Contracts;
using Game.Features.Duel.Contracts;
using HCGF.Contracts.Lifecycle;
using HCGF.Contracts.Analytics;
using HCGF.Contracts.Platform;
using System;
using System.Buffers;
using System.Collections.Generic;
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
            // A checkpoint may end immediately after one deterministic refill.
            if (Encode(replay) != payload &&
                (replay.TryMergeFirstMatchingPair(out _, out _) || Encode(replay) != payload)) return false;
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

    public interface IVaultLab : IDisposable
    {
        string Stats { get; }
        string Tap(int index);
    }

    public interface IRailLab : IDisposable
    {
        bool HasActiveRun { get; }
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
        bool HasActiveRun { get; }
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
        public bool StageWon { get; }
        public int StageNumber { get; }
        public string RoundStats { get; }
        public bool TrailTransition { get; }
        public IReadOnlyList<int> Cells { get; }

        public OrbitMergeHudState(
            string title, int score, int targetScore, long coins, long paidGems,
            bool hasNoAds, bool consentGranted, bool canUndo, string language, string status, IReadOnlyList<int> cells,
            BoardMode mode, bool beaconPaused, bool finished, bool stageWon, int stageNumber, string roundStats,
            bool vibrate, HapticStrength strength, int inbox, int news, int unread, bool trailTransition)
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
            StageWon = stageWon;
            StageNumber = stageNumber;
            RoundStats = roundStats;
            TrailTransition = trailTransition;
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
        private readonly IDisposable _inboxWatch, _newsWatch, _homeWatch;
        private int _inbox, _news, _unread;
        private IReadOnlyList<int> _cells;
        private readonly Action<string> _showToast;
        private readonly Lazy<IRailLab> _rail;
        private readonly Lazy<ISessionLab> _sessions;
        private readonly Lazy<IEventLab> _eventsLab;
        private readonly Lazy<SummitPanel> _summit;
        private readonly Lazy<IOrderLab> _orderLab;
        private readonly Lazy<IAdLab> _adLab;
        private readonly Lazy<IDebugLab> _debugLab;
        private readonly ReactiveProperty<OrbitMergeHudState> _hudState;
        private string _status = "Ready";
        private bool _disposed;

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
            Func<ISaveLab> createLab,
            Lazy<IVaultLab> vault,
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
            Lazy<IDebugLab> debugLab, Lazy<IAdLab> adLab, Lazy<IOrderLab> orderLab, Lazy<SummitPanel> summit, Lazy<IEventLab> eventsLab, Lazy<ISessionLab> sessions, Lazy<IRailLab> rail,
            Func<IDuelRound> createDuel, Func<BoardMode, IStageGame> createStage)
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
            _redDots = redDots ?? throw new ArgumentNullException(nameof(redDots));
            if (events == null) throw new ArgumentNullException(nameof(events));
            _haptics = haptics ?? throw new ArgumentNullException(nameof(haptics));
            _moves = moves;
            _body = body;
            _createLab = createLab;
            _vault = vault;
            _trailStage = trail;
            _pressure = pressure;
            _createTurn = createTurn;
            _beacon = beacon;
            _live = live;
            _sound = sound;
            _tuning = tuning;
            _analytics = analytics;
            _setOffline = setOffline;
            _redacted = redacted;
            _showToast = showToast;

            _device = device;
            _debugLab = debugLab;
            _adLab = adLab;
            _orderLab = orderLab;
            _summit = summit;
            _rail = rail;
            _createStage = createStage ?? throw new ArgumentNullException(nameof(createStage));
            _createDuel = createDuel ?? throw new ArgumentNullException(nameof(createDuel));
            _sessions = sessions;
            _eventsLab = eventsLab;

            // The container can only dispose successfully constructed instances.
            try
            {
                // Subscribe delivers the initial count. Avoid repeated path parsing on unrelated updates.
                _inboxWatch = redDots.Subscribe("home/inbox", count => _inbox = count);
                _newsWatch = redDots.Subscribe("home/news", count => _news = count);
                _homeWatch = redDots.Subscribe("home", count => _unread = count);
                _pauseSubscription = events.Subscribe<AppPauseEvent>(evt =>
                {
                    if (evt.IsPaused) _turn?.Cancel();
                    if (evt.IsPaused && !_beacon.Paused) _beacon.TogglePause();
                });
                _hudState = new ReactiveProperty<OrbitMergeHudState>(BuildSnapshot());
            }
            catch
            {
                ReleaseSubscriptions();
                throw;
            }
        }

        private void ReleaseSubscriptions()
        {
            _pauseSubscription?.Dispose();
            _homeWatch?.Dispose();
            _newsWatch?.Dispose();
            _inboxWatch?.Dispose();
        }

        // Count only labs accessed by this use case. Boot recovery also resolves IOrderLab.
        public int AccessedLabCount =>
            (_saveLab == null ? 0 : 1) + (_vault.IsValueCreated ? 1 : 0) +
            (_rail.IsValueCreated ? 1 : 0) + (_sessions.IsValueCreated ? 1 : 0) +
            (_eventsLab.IsValueCreated ? 1 : 0) + (_summit.IsValueCreated ? 1 : 0) +
            (_orderLab.IsValueCreated ? 1 : 0) + (_adLab.IsValueCreated ? 1 : 0) +
            (_debugLab.IsValueCreated ? 1 : 0);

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
        // Container owns the singleton. Ordinary play must not create lab accounts or seed their stores.
        private readonly Func<ISaveLab> _createLab;
        private ISaveLab _saveLab;
        private ISaveLab Lab => _saveLab ??= _createLab();
        private string _coinText, _title;
        private readonly DevicePanel _device;
        private readonly Lazy<IVaultLab> _vault;
        private bool _vaultStarted;
        private readonly ITrailStage _trailStage;
        private readonly IMemoryPressureService _pressure;
        private TrailRound _trail;
        private bool _trailTransition;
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
        private readonly Func<BoardMode, IStageGame> _createStage;
        private IStageGame _stageGame;
        private readonly Func<IDuelRound> _createDuel;
        private IDuelRound _duel;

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
            if (RecoverBeforeAction()) return;
            if (mode == BoardMode.Meteor && _mode != BoardMode.Meteor && _tuning.Stopped)
            {
                PublishState("Meteor disabled. Open Config Lab and tap Allow.");
                return;
            }
            ExitCurrentMode();
            _mode = mode == _mode ? BoardMode.Merge : mode;
            if (_mode == BoardMode.Merge)
            {
                PublishState("Back to Orbit Merge");
                return;
            }

            try { StartRound(); }
            catch
            {
                // A failed factory has no run to close. A failed Open may already own one.
                try { ExitCurrentMode(); }
                finally
                {
                    _mode = BoardMode.Merge;
                    PublishState("Could not open sample. Back to Orbit Merge");
                }
                throw;
            }
        }

        private static void CloseIfCreated<T>(Lazy<T> lab) where T : IDisposable
        {
            if (lab.IsValueCreated) lab.Value.Dispose();
        }

        // The container owns the lab shells. End only the active run, without resolving inactive labs.
        private void ExitCurrentMode()
        {
            _screenRevision++;
            switch (_mode)
            {
                case BoardMode.Trail: LeaveTrail(); break;
                case BoardMode.Device: _device.Close(); break;
                case BoardMode.Sound: _sound.Close(); break;
                case BoardMode.Config: _tuning.CancelFetch(); break;
                case BoardMode.DebugLab: CloseIfCreated(_debugLab); break;
                case BoardMode.Rail: CloseIfCreated(_rail); break;
                case BoardMode.SessionLab: CloseIfCreated(_sessions); break;
                case BoardMode.EventLab: CloseIfCreated(_eventsLab); break;
                case BoardMode.Summit: CloseIfCreated(_summit); break;
                case BoardMode.OrderLab: CloseIfCreated(_orderLab); break;
                case BoardMode.AdLab: CloseIfCreated(_adLab); break;
            }
            StopForge();
            _beacon.Stop();
            _stageGame = null;
            _duel = null;
            _meteor = null;
            _snake = null;
            _body.Clear();
            _cargo = null;
            _moves.Clear();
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
                    if (_trail != null && _trailStage.Loaded && !_trailStage.Busy) _trail = _trailStage.CreateRound();
                    PublishState(_trail != null ? "Cover every dot, then reach EXIT." : "Load: Trail. Abort: cancel. Slide: new scene.");
                    break;
                case BoardMode.Device:
                    PublishState("Tap 1 to 8. Record: silent, 30s, no share.");
                    break;
                case BoardMode.Vault:
                    PublishState(_vaultStarted ? "Simulated balances. Reset clears A and B." : _vault.Value.Tap(0));
                    _vaultStarted = true;
                    break;
                case BoardMode.Rail:
                    PublishState(_rail.Value.Open());
                    break;
                case BoardMode.SessionLab:
                    PublishState(_sessions.Value.Open());
                    break;
                case BoardMode.EventLab:
                    PublishState(_eventsLab.Value.Open());
                    break;
                case BoardMode.Summit:
                    PublishState(_summit.Value.Open());
                    break;
                case BoardMode.OrderLab:
                    PublishState(_orderLab.Value.Open());
                    break;
                case BoardMode.AdLab:
                    PublishState(_adLab.Value.Open());
                    break;
                case BoardMode.DebugLab:
                    PublishState(_debugLab.Value.Open());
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
                case BoardMode.Memory:
                case BoardMode.Lights:
                case BoardMode.Prism:
                case BoardMode.Pulse:
                    _stageGame ??= _createStage(_mode);
                    _stageGame.StartRound();
                    PublishState(_stageGame.Status);
                    break;
                case BoardMode.Duel:
                    _duel = _createDuel();
                    PublishState(_duel.Status);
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
            if (_trailTransition || _trailStage.Busy) { PublishState("Scene transition in progress."); return; }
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
            _trailTransition = true;
            string result;
            try
            {
                PublishState(index == 16 ? "Unloading..." : "Loading...");
                result = index == 16 ? await _trailStage.CloseAsync() : await _trailStage.OpenAsync(index == 1, ct);
            }
            finally { _trailTransition = false; }
            if (version != _trailVersion || ct.IsCancellationRequested)
            {
                if (_mode == BoardMode.Trail && !ct.IsCancellationRequested) PublishState("Ready");
                return;
            }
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
            if (_disposed || RecoverBeforeAction()) return;
            var revision = _screenRevision;
            if (index == 18 && (_mode == BoardMode.Sound || _mode == BoardMode.Trail))
            {
                var mode = _mode;
                var generation = _trailVersion;
                await _pressure.TrimMemoryAsync(1, ct);
                if (!_disposed && mode == _mode && generation == _trailVersion && revision == _screenRevision && !ct.IsCancellationRequested)
                    PublishState("Low memory simulated. Check pool or cache.");
                return;
            }
            if (_mode == BoardMode.Trail) { await TrailAsync(index, ct); return; }
            if (_mode == BoardMode.Device)
            {
                var result = await _device.TapAsync(index, ct);
                if (result != null && IsCurrentScreen(BoardMode.Device, revision, ct)) PublishState(result);
                return;
            }
            if (_mode == BoardMode.Rail) { PublishState(_rail.Value.Tap(index)); return; }
            if (_mode == BoardMode.SessionLab) { PublishState(_sessions.Value.Tap(index)); return; }
            if (_mode == BoardMode.EventLab) { PublishState(_eventsLab.Value.Tap(index)); return; }
            if (_mode == BoardMode.Summit)
            {
                var climb = await _summit.Value.TapAsync(index, ct);
                if (climb != null && IsCurrentScreen(BoardMode.Summit, revision, ct)) PublishState(climb);
                return;
            }
            if (_mode == BoardMode.OrderLab)
            {
                PublishState("Checking order...");
                var orderMessage = await _orderLab.Value.TapAsync(index, ct);
                if (orderMessage != null && IsCurrentScreen(BoardMode.OrderLab, revision, ct)) PublishState(orderMessage);
                return;
            }
            if (_mode == BoardMode.AdLab)
            {
                if (index == 7) PublishState("Waiting for ad close...");
                var adMessage = await _adLab.Value.TapAsync(index, ct);
                if (adMessage != null && IsCurrentScreen(BoardMode.AdLab, revision, ct)) PublishState(adMessage);
                return;
            }
            if (_mode == BoardMode.Vault) { PublishState(_vault.Value.Tap(index)); return; }
            if (_forge != null) { await ForgeAsync(index, ct); return; }
            if (_mode == BoardMode.DebugLab)
            {
                if (index != 14) PublishState(_debugLab.Value.Tap(index));
                else
                {
                    PublishState("Requesting BFF time...");
                    var status = await _debugLab.Value.SyncAsync(ct);
                    if (status != null && IsCurrentScreen(BoardMode.DebugLab, revision, ct))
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
                    var status = await Lab.RaceAsync(ct);
                    if (IsCurrentScreen(BoardMode.SaveLab, revision, ct)) PublishState(status);
                }
                else if (index == 16 || index == 17)
                {
                    PublishState("Checking guest migration...");
                    var result = await Lab.MoveAsync(index == 17, ct);
                    if (IsCurrentScreen(BoardMode.SaveLab, revision, ct)) PublishState(result);
                }
                else PublishState(Lab.Tap(index));
                return;
            }
            if (_mode == BoardMode.Config)
            {
                _tuning.CancelFetch();
                if (index == 16 || index == 17 || index == 18)
                {
                    if (index != 18) PublishState("Fetching Meteor config...");
                    var result = index == 18 ? await _tuning.TestReferencesAsync(ct) : await _tuning.FetchAsync(index == 17, ct);
                    if (result != null && IsCurrentScreen(BoardMode.Config, revision, ct)) PublishState(result);
                }
                else if (index == 15) SelectMode(BoardMode.Meteor);
                else PublishState(_tuning.Tap(index));
                return;
            }
            if (_mode == BoardMode.Sound)
            {
                var status = await _sound.TapAsync(index, ct);
                if (IsCurrentScreen(BoardMode.Sound, revision, ct)) PublishState(status);
                return;
            }
            if (_mode != BoardMode.Live) { PlayCell(index); return; }
            if (index == 15) { SelectMode(BoardMode.Snake); return; }
            var message = await _live.TapAsync(index, ct);
            if (IsCurrentScreen(BoardMode.Live, revision, ct)) PublishState(message);
        }

        public void PlayCell(int index)
        {
            if (RecoverBeforeAction()) return;
            string message;
            if (_mode == BoardMode.Beacon)
            {
                if (!_beacon.Tap(index)) return;
                message = _status;
            }
            else if (_stageGame != null)
            {
                if (!_stageGame.Tap(index)) return;
                message = _stageGame.Status;
            }
            else if (_snake != null && _snake.Step(index))
                message = _snake.Won ? "Feast complete!" : _snake.Finished ? "Collision! Try again." : "Move H one step toward F.";
            else if (_meteor != null && _meteor.Fire(index))
                message = _meteor.Won ? "Sector clear!" : _meteor.Finished ? "Impact! Retry this sector." :
                    "Numbers show hits left. Fire in the same lane.";
            else if (_cargo != null && _cargo.Move(index))
                message = _cargo.Finished ? "Delivered!" : "Push B onto D. Undo to escape a dead end.";
            else if (_duel != null && _duel.Play(index))
                message = _duel.Status;
            else return;
            var won = _stageGame?.Won == true || _beacon.Round?.Won == true || _snake?.Won == true || _meteor?.Won == true || _cargo?.Finished == true || _duel?.Won == true;
            if (won && !_winRecorded)
            {
                _winRecorded = true;
                _live.RecordRun();
            }
            if (_mode != BoardMode.Beacon) PublishState(message);
            if (_stageGame == null) _haptics.Play(won ? HapticIntensity.Success : HapticIntensity.Light);
        }

        public void PrimaryAction()
        {
            if (RecoverBeforeAction()) return;
            if (_mode == BoardMode.Trail && (_trailTransition || _trailStage.Busy || (_trail != null && !_trailStage.Loaded))) return;
            if ((_mode == BoardMode.Trail && _trail == null) || _mode == BoardMode.Device || _mode == BoardMode.Vault || _mode == BoardMode.Rail || _mode == BoardMode.SessionLab || _mode == BoardMode.EventLab || _mode == BoardMode.Summit || _mode == BoardMode.OrderLab || _mode == BoardMode.AdLab || _mode == BoardMode.DebugLab || _mode == BoardMode.SaveLab || _mode == BoardMode.Live || _mode == BoardMode.Sound || _mode == BoardMode.Config) SelectMode(_mode);
            else if (_mode == BoardMode.Merge) MergePair();
            else StartRound();
        }

        // A recovery tap never doubles as a second gameplay command.
        private bool _pendingBoard;
        private bool RecoverBeforeAction()
        {
            if (!_pendingBoard && !_save.RecoveryRequired) return false;
            if (_save.RecoveryRequired) _save.RetryPendingRecovery();
            if (_save.RecoveryRequired)
            {
                PublishState("Save pending. Retry after storage recovers.");
                return true;
            }
            if (_pendingBoard)
            {
                _pendingBoard = false;
                _board.LoadState(_saveModel.Score, _saveModel.TotalMerges, _saveModel.Cells);
            }
            PublishState("Save recovered. Ready to play.");
            return true;
        }

        private bool CommitBoard(ISaveBatch batch)
        {
            var result = _save.Commit(batch);
            if (result.Status == SaveCommitStatus.Indeterminate)
            {
                _pendingBoard = true;
                RecoverBeforeAction();
                return !_pendingBoard;
            }
            return result.Succeeded;
        }

        public bool MergePair()
        {
            if (RecoverBeforeAction()) return false;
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
                committed = prepared && CommitBoard(batch);
            }
            if (!committed)
            {
                if (_pendingBoard) return false;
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
            if (RecoverBeforeAction()) return false;
            if (!_board.TryUndo())
            {
                PublishState("Nothing to undo");
                return false;
            }
            bool committed;
            using (var batch = _save.BeginBatch(SaveBucket.HotProgress))
            {
                _saveModel.SaveFrom(batch, _board);
                committed = CommitBoard(batch);
            }
            if (!committed)
            {
                if (_pendingBoard) return false;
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
                    var count = action == PreferenceAction.Inbox ? _inbox : _news;
                    _redDots.SetCount(path, count > 0 ? count - 1 : 1);
                    PublishState($"Home unread: {_unread}   /   Tap an empty inbox to add one.");
                    return;
            }
            _haptics.Play(HapticIntensity.Medium);
            PublishState(_haptics.Enabled ? "Haptics: " + _haptics.Strength : "Haptics off");
        }

        public bool ConsentGranted => _consent.AllowsThirdPartySdks;

        private bool ConsentSavePending =>
            _consent is IConsentPersistenceStatus status && status.HasUnsavedDecision;

        public void DenyPrivacyConsent()
        {
            var withdrawing = ConsentGranted;
            _consent.ApplyDecision(ConsentState.Denied);
            PublishState(ConsentSavePending ? "Off now. Save failed: retry Decline" : withdrawing ? "Consent withdrawn" : "Ads and analytics declined");
        }

        public void GrantPrivacyConsent(bool personalized)
        {
            _consent?.ApplyDecision(personalized ? ConsentState.GrantedPersonalized : ConsentState.GrantedNonPersonalized);
            PublishState(ConsentSavePending ? "Off now. Save failed: retry choice" : personalized ? "Consent: Personalized" : "Consent: Non-Personalized");
        }

        public async UniTask<OperationResult> WatchRewardedDoubleCoinsAsync(CancellationToken ct = default)
        {
            if (_disposed) return OperationResult.Cancelled();
            if (RecoverBeforeAction()) return OperationResult.Unavailable(ErrorCode.SaveRecoveryRequired);
            var revision = _screenRevision;
            var opId = OperationId.Compose("rv", Guid.NewGuid().ToString("N"));
            var req = RewardedAdRequest.Single("rv_bonus", opId, "coins", 100, multiplierPercent: 200, extraAmount: 0);
            var res = await _ads.Rewarded.ShowQuotedAsync(req, ct);
            if (!_disposed && !ct.IsCancellationRequested && revision == _screenRevision)
                PublishState(res.Succeeded ? "Rewarded Ad +200 Coins!" : $"Rewarded Ad: {res.Status} ({res.Reason})");
            return res;
        }

        public async UniTask<OperationResult> TryInterstitialAsync(CancellationToken ct = default)
        {
            if (_disposed) return OperationResult.Cancelled();
            var revision = _screenRevision;
            var ctx = new AdPlacementContext("level_end", "inter_end");
            var res = await _ads.Interstitial.TryShowAsync(ctx, ct);
            if (!_disposed && !ct.IsCancellationRequested && revision == _screenRevision)
                PublishState(res.Succeeded ? "Interstitial shown" : $"Interstitial suppressed: {res.Reason}");
            return res;
        }

        public async UniTask<OperationResult> BuyNoAdsPackAsync(CancellationToken ct = default)
        {
            if (ct.IsCancellationRequested) return OperationResult.Cancelled();
            if (RecoverBeforeAction()) return OperationResult.Unavailable(ErrorCode.SaveRecoveryRequired);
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
                    if (!CommitBoard(batch))
                    {
                        if (_pendingBoard) return;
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
            if (RecoverBeforeAction()) return;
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

        private void PublishState(string status)
        {
            if (_disposed) return;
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

            // Compare actual cell values so undo, restore and async completions cannot miss invalidation.
            int[] changed = _cells == null ? new int[OrbitMergeBoard.CellCount] : null;
            for (var i = 0; i < OrbitMergeBoard.CellCount; i++)
            {
                var value = _stageGame != null ? _stageGame[i] :
                    _mode == BoardMode.Rail ? _rail.Value.Cell(i) : _mode == BoardMode.Summit ? _summit.Value.Cell(i) : _mode == BoardMode.Device ? _device.Cell(i) : _mode == BoardMode.Trail ? (_trail?[i] ?? -1) : _forge != null ? (i == 7 ? _forge.Attack : (int)_forge[i - 4]) : _beacon.Round?[i] ?? _snake?[i] ?? _meteor?[i] ?? _cargo?[i] ?? _duel?[i] ?? _board.GetCell(i);
                if (changed == null)
                {
                    if (_cells[i] == value) continue;
                    changed = new int[OrbitMergeBoard.CellCount];
                    for (var j = 0; j < i; j++) changed[j] = _cells[j];
                }
                changed[i] = value;
            }
            if (changed != null) _cells = Array.AsReadOnly(changed);

            var title = _loc != null ? _loc.Get(LocalizationKeys.item_coins) : "Orbit Merge";
            if (_title == null || title != _coinText)
            {
                _coinText = title;
                _title = "Orbit Merge - " + title;
            }
            return new OrbitMergeHudState(
                vibrate: _haptics.Enabled,
                strength: _haptics.Strength,
                inbox: _inbox,
                news: _news,
                unread: _unread,
                title: _title,
                score: _board.Score,
                targetScore: targetScore,
                coins: _economy != null ? _economy.GetTotal("coins") : 0,
                paidGems: _economy != null ? _economy.GetBalance("gems").Paid : 0,
                hasNoAds: _entitlements != null && _entitlements.HasEntitlement("no_ads"),
                consentGranted: _consent != null && _consent.AllowsThirdPartySdks,
                canUndo: _mode == BoardMode.Trail ? _trail != null : _cargo != null ? _moves.CanUndo : _board.CanUndo,
                language: _loc?.CurrentLanguage ?? "en",
                status: _status,
                trailTransition: _trailTransition,
                cells: _cells,
                mode: _mode,
                beaconPaused: _beacon.Paused,
                stageWon: _stageGame?.Won == true, stageNumber: _stageGame?.Stage ?? 0,
                finished: _stageGame?.Finished ?? _trail?.Won ?? _forge?.Finished ?? _beacon.Round?.Finished ?? _snake?.Finished ?? _meteor?.Finished ?? _cargo?.Finished ?? _duel?.Finished ?? false,
                roundStats: ReadRoundStats());
        }

        // Resolve only the active lab. Reading a Lazy.Value here can create the service.
        private string ReadRoundStats()
        {
            if (_stageGame != null) return _stageGame.Stats;
            if (_mode == BoardMode.Trail)
                return _trail == null
                    ? $"OrbitTrail   Scenes {(_trailStage.Loaded ? 1 : 0)}   {_trailStage.MarkerStats}"
                    : $"Scenes 1   Tiles {_trail.Count}/{_trail.Target}   {_trailStage.MarkerStats}";
            if (_forge != null) return $"Boss {_forge.Stage}/3   HP {_forge.State.Boss}   You {_forge.State.Health}   Energy {_forge.State.Energy}   Block {_forge.State.Shield}";
            if (_mode == BoardMode.Rail) return _rail.Value.Stats;
            if (_mode == BoardMode.SessionLab) return _sessions.Value.Stats;
            if (_mode == BoardMode.EventLab) return _eventsLab.Value.Stats;
            if (_mode == BoardMode.Summit) return _summit.Value.Stats;
            if (_mode == BoardMode.OrderLab) return _orderLab.Value.Stats;
            if (_mode == BoardMode.AdLab) return _adLab.Value.Stats;
            if (_mode == BoardMode.Device) return _device.Stats;
            if (_mode == BoardMode.Vault) return _vault.Value.Stats;
            if (_mode == BoardMode.DebugLab) return _debugLab.Value.Stats;
            if (_mode == BoardMode.SaveLab) return Lab.Stats;
            if (_beacon.Round != null)
                return $"Hits {_beacon.Round.Hits}/8   Lives {_beacon.Round.Lives}   {(_beacon.Paused ? "Paused" : _beacon.Round.Finished ? "End" : _beacon.Round.Deadline.ToString("0.##") + "s / tap")}";
            if (_mode == BoardMode.Config) return _tuning.Stats;
            if (_mode == BoardMode.Sound) return _sound.Stats;
            if (_mode == BoardMode.Live) return _live.Stats;
            if (_snake != null) return $"Fruit {_snake.Eaten}/5     Length {_body.Length}     Reused {_body.Reused}";
            if (_meteor != null) return $"Sector {_sector}/4    Cleared {_meteor.Destroyed}/8    Drop in {_meteor.UntilDrop}";
            if (_cargo != null) return $"Dock {_stage}/2     Steps: {_cargo.Steps}     Redo: {(_moves.CanRedo ? "yes" : "no")}";
            return string.Empty;
        }

        // The same mode can be reopened while a previous request is still in flight.
        private bool IsCurrentScreen(BoardMode mode, int revision, CancellationToken ct) =>
            !_disposed && !ct.IsCancellationRequested && _mode == mode && revision == _screenRevision;

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            try { ExitCurrentMode(); }
            finally
            {
                ReleaseSubscriptions();
                _hudState.Dispose();
                _sound.Dispose();
                CloseIfCreated(_vault);
            }
        }
    }
}

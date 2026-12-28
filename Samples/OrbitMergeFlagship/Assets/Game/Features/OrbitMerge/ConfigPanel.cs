using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using Game.Core.Configs.Generated;
using HCGF.Contracts.Config;

namespace Game.Features.OrbitMerge
{
    public interface IMeteorPolicy
    {
        bool Frozen { get; }
        bool Enrolled { get; }
        string FirstExposure { get; }
        void ApplyTestPayload(string version, string value);
        UniTask<string> FetchAsync(bool fail, CancellationToken ct);
        void CancelFetch();
        bool Rollback();
        void SetExperiment(bool eligible);
        void SetFrozen(bool frozen);
        void Stop(bool stopped);
        void RecordStart(int sector);
    }

    public sealed class ConfigPanel
    {
        public const string IntervalKey = "orbit.meteor.interval";
        public const string StopKey = "orbit.meteor.disabled";
        public const string ExperimentKey = "orbit.meteor.pace.v1";
        internal static readonly string[] Labels =
        {
            "Table", "V1", "V2", "Undo",
            "99", "NaN", "Empty", "Info",
            "A/B", "Exit AB", "Freeze", "Thaw",
            "Kill", "Allow", "First", "Play"
        };

        private readonly IConfigService _tables;
        private readonly IRemoteConfigService _remote;
        private readonly IExperimentService _experiments;
        private readonly IMeteorPolicy _policy;
        private readonly Func<CancellationToken, UniTask<string>> _testReferences;
        private readonly bool _allowDevMutators;
        private int _row;

        public ConfigPanel(IConfigService tables, IRemoteConfigService remote,
            IExperimentService experiments, IMeteorPolicy policy,
            Func<CancellationToken, UniTask<string>> testReferences,
            bool allowDevMutators = true)
        {
            _tables = tables;
            _remote = remote;
            _experiments = experiments;
            _policy = policy;
            _testReferences = testReferences;
            _allowDevMutators = allowDevMutators;
        }

        public bool Stopped => _remote.IsEmergencyStopped(StopKey);
        public int Interval => _remote.GetInt(IntervalKey, 2);
        public string Stats => $"Drop {Interval}   {_remote.ActiveVersion}   AB {(_policy.Enrolled ? _experiments.GetVariant(ExperimentKey) : "-")}   {(_policy.Frozen ? "Frozen" : "Live")}   {(Stopped ? "OFF" : "ON")}";
        public void RecordStart(int sector)
        {
            if (_policy.Enrolled && !Stopped) _policy.RecordStart(sector);
        }

        public UniTask<string> FetchAsync(bool fail, CancellationToken ct) => _policy.FetchAsync(fail, ct);
        public UniTask<string> TestReferencesAsync(CancellationToken ct) => _testReferences(ct);
        public void CancelFetch() => _policy.CancelFetch();

        public string Tap(int cell)
        {
            if (!_allowDevMutators && cell != 0 && cell != 7 && cell != 14)
                return "Development build only";
            switch (cell)
            {
                case 0:
                    var rows = _tables.Get<LevelConfigTable>().All;
                    if (rows.Count == 0) return "No levels";
                    var level = rows[_row++ % rows.Count];
                    if (!_tables.Get<ItemConfigTable>().TryGet(level.RewardItemId, out var item))
                        return "Missing reward reference";
                    return $"Level {level.LevelId}   Target {level.TargetScore}   Reward {level.RewardAmount} {item.Id}";
                case 1: _policy.ApplyTestPayload("v1", "3"); break;
                case 2: _policy.ApplyTestPayload("v2", "4"); break;
                case 3: return _policy.Rollback() ? "Remote version restored" : "No previous version";
                case 4: _policy.ApplyTestPayload("bad", "99"); break;
                case 5: _policy.ApplyTestPayload("bad", "NaN"); break;
                case 6: _policy.ApplyTestPayload("empty", null); break;
                case 7: return "Static 2, V1 3, V2 4, A 5, B 6 shots per drop";
                case 8:
                case 9:
                    if (_policy.Frozen) return "Thaw before changing enrollment";
                    _policy.SetExperiment(cell == 8);
                    return cell == 8 ? "Play Meteor to record first exposure" : "Experiment override removed";
                case 10:
                    if (_policy.Frozen) return "Already frozen";
                    _policy.SetFrozen(true);
                    return "Frozen. Change V1 or V2, then Thaw.";
                case 11: _policy.SetFrozen(false); return "Live values restored";
                case 12:
                case 13:
                    _policy.Stop(cell == 12);
                    return Stopped ? "Meteor disabled, even when frozen" : "Meteor enabled";
                case 14: return _policy.FirstExposure;
                default: return "Unknown configuration action";
            }
            return "Local test payload. Drop shows effective shots.";
        }
    }
}

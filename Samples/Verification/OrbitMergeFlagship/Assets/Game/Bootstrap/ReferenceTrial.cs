using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using Game.Core.Configs.Generated;
using HCGF.Config;
using HCGF.Contracts.Config;

namespace Game.Bootstrap
{
    // Config Lab owns this sandbox. Never replace the registered gameplay service.
    internal sealed class ReferenceTrial
    {
        private enum Step { Broken, Cancel, Retry }
        private readonly IConfigService _sandbox;
        private readonly Candidate<ItemConfigTable> _items = new Candidate<ItemConfigTable>();
        private readonly Candidate<LevelConfigTable> _levels = new Candidate<LevelConfigTable>();
        private Step _step;
        private CancellationTokenSource _cancelAtValidation;

        public ReferenceTrial()
        {
            _sandbox = new ConfigService(new IConfigTableLoader[] { _items, _levels },
                new IConfigReferenceValidator[] { new DelegateConfigReferenceValidator(Validate) });
        }

        private void Validate(Func<Type, object> resolve)
        {
            ((LevelConfigTable)resolve(typeof(LevelConfigTable))).ValidateReferences(resolve);
            _cancelAtValidation?.Cancel();
        }

        private void Stage(string reward, int amount)
        {
            _items.Table = new ItemConfigTable(new[] { new ItemConfigRow("coins", "item_coins", 999999) });
            _levels.Table = new LevelConfigTable(new[] { new LevelConfigRow(1, 100, reward, amount) });
        }

        public async UniTask<string> AdvanceAsync(CancellationToken ct)
        {
            if (_step == Step.Broken)
            {
                Stage("coins", 50);
                await _sandbox.LoadAllAsync(ct);
            }
            var items = _sandbox.Get<ItemConfigTable>();
            var levels = _sandbox.Get<LevelConfigTable>();
            Stage(_step == Step.Broken ? "missing" : "coins", 90);

            string result;
            using var request = CancellationTokenSource.CreateLinkedTokenSource(ct);
            if (_step == Step.Cancel) _cancelAtValidation = request;
            try
            {
                await _sandbox.LoadAllAsync(request.Token);
                if (_step != Step.Retry) return "Unexpected publish. Check reference validation.";
                result = "Retry applied";
            }
            catch (InvalidOperationException e) when (_step == Step.Broken && e.Message.Contains("RewardItemId"))
            {
                result = "Bad ref blocked";
            }
            catch (OperationCanceledException) when (_step == Step.Cancel && request.IsCancellationRequested && !ct.IsCancellationRequested)
            {
                result = "Canceled";
            }
            finally { _cancelAtValidation = null; }

            var currentItems = _sandbox.Get<ItemConfigTable>();
            var currentLevels = _sandbox.Get<LevelConfigTable>();
            var applied = _step == Step.Retry;
            if (currentItems != (applied ? _items.Table : items) || currentLevels != (applied ? _levels.Table : levels))
                return "Unexpected table replacement";
            var row = currentLevels.All[0];
            _step = applied ? Step.Broken : _step == Step.Broken ? Step.Cancel : Step.Retry;
            var next = _step == Step.Cancel ? "cancel" : _step == Step.Retry ? "retry" : "bad ref";
            return $"{result}: {row.RewardAmount} {row.RewardItemId}. Next: {next}";
        }

        private sealed class Candidate<T> : IConfigTableLoader where T : class
        {
            public T Table { get; set; }
            public Type TableType => typeof(T);
            public UniTask<object> LoadTableAsync(CancellationToken ct) => UniTask.FromResult<object>(Table);
        }
    }
}

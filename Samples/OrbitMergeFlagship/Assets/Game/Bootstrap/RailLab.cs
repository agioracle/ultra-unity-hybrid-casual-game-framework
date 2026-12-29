using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using Game.Core;
using Game.Features.OrbitMerge;
using HCGF.Kernel.Identity;
using HCGF.Runtime.Events;
using HCGF.Runtime.Lifecycle;

namespace Game.Bootstrap
{
    internal sealed class RailLab : IRailLab
    {
        private readonly Func<PlayerSessionService> _sessionFactory;
        private readonly Func<SerialAsyncQueue> _queueFactory;
        private readonly StructEventBus _bus;
        private PlayerSessionService _session;
        public bool HasActiveRun => _session != null;
        private SerialAsyncQueue _queue;
        private UniTaskCompletionSource _signal;
        private RailYard _yard;
        private int _stage, _errors, _listeners, _cancelled;
        private bool _fault;
        private string _player;
        private readonly struct Dispatch
        {
            public readonly bool Ship;
            public Dispatch(bool ship) => Ship = ship;
        }

        public RailLab(Func<PlayerSessionService> session, Func<SerialAsyncQueue> queue, StructEventBus bus)
        {
            _sessionFactory = session;
            _queueFactory = queue;
            _bus = bus;
        }

        public string Stats => $"{_player} L{_stage}   Orders {_yard.Orders.Substring(_yard.Shipped)}   Moves {_yard.Moves}";
        public int Cell(int index) => index == 15 && _yard.Won && _stage == 1 ? 1 : _yard.Cell(index);

        public string Open()
        {
            Dispose();
            _session = _sessionFactory();
            return Start("A", 1);
        }

        private string Start(string player, int stage)
        {
            _cancelled = 0;
            var owner = _session.SignIn(new PlatformScope("com.studio.rail", "local", PlayerId.Parse("rail_" + player)), true);
            _player = player;
            _stage = stage;
            _yard = new RailYard(stage);
            _errors = 0;
            _fault = false;
            _queue = _queueFactory();
            var scope = _session.PlayerScope;
            scope.Track(_queue);
            scope.Track(_bus.Subscribe<Dispatch>(evt =>
            {
                if (_fault && evt.Ship) throw new InvalidOperationException("Rail demo listener");
            }));
            scope.Track(_bus.Subscribe<Dispatch>(evt =>
            {
                _listeners++;
                if (evt.Ship && _session.IsCurrent(owner)) _signal?.TrySetResult();
            }));
            _queue.StepFailed += ex => _errors++;
            _bus.ErrorHandler = ex => _errors++;
            foreach (char order in _yard.Orders)
            {
                _queue.Enqueue(async token =>
                {
                    var gate = new UniTaskCompletionSource();
                    _signal = gate;
                    using (token.Register(() => { _cancelled++; gate.TrySetCanceled(token); }))
                    {
                        await gate.Task;
                        if (token.IsCancellationRequested || !_session.IsCurrent(owner)) return;
                        _yard.Ship(order);
                        _signal = null;
                    }
                });
                _queue.Enqueue(token =>
                {
                    if (_fault) { _fault = false; throw new InvalidOperationException("Rail demo notification"); }
                    return UniTask.CompletedTask;
                });
            }
            _listeners = 0;
            _bus.Publish(new Dispatch(false));
            return $"Listeners {_listeners}   Canceled {_cancelled}   Pending {_queue.PendingCount}";
        }

        public string Tap(int index)
        {
            if (index == 13) return Start(_player == "A" ? "B" : "A", 1);
            if (index == 15) return Start(_player, _yard.Won && _stage == 1 ? 2 : _stage);
            if (_yard.Won || _yard.Lost) return Outcome();
            if (index == 14)
            {
                _fault = !_fault;
                return _fault ? "Next ship: two observer faults" : "Faults off";
            }
            if (index == 12)
            {
                if (!_yard.CanShip) return "Select the first order's letter";
                _listeners = 0;
                _bus.Publish(new Dispatch(true));
                if (_yard.Won || _yard.Lost) return Outcome();
                return $"Sent {_yard.Shipped}   Listeners {_listeners}   Errors {_errors}   Pending {_queue.PendingCount}";
            }
            if ((uint)index >= 12) return "Choose a track";
            var result = _yard.Pick(index % 4);
            return _yard.Lost ? Outcome() : result;
        }

        private string Outcome() => _yard.Won
            ? (_stage == 1 ? "Delivered! Tap Next" : "All eight delivered!") + "   Pending " + _queue.PendingCount
            : "Blocked. Retry to rearrange.";

        public void Dispose()
        {
            _session?.Dispose();
            _session = null;
            _signal = null;
            _queue = null;
            _bus.ErrorHandler = null;
        }
    }
}

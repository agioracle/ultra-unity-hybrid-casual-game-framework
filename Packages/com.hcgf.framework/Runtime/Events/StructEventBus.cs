using System;
using System.Collections.Generic;
using HCGF.Contracts.Lifecycle;

namespace HCGF.Runtime.Events
{
    /// <summary>
    /// Zero-allocation post-commit struct event bus (steady-state publish allocates 0 bytes).
    /// Supports re-entrant unsubscribe safely via deferred compaction and isolates listener exceptions.
    /// </summary>
    public sealed class StructEventBus : IEventBus
    {
        private readonly Dictionary<Type, IChannel> _channels = new Dictionary<Type, IChannel>();

        /// <summary>Optional listener exception observer (kept as property so DI containers use parameterless ctor).</summary>
        public Action<Exception> ErrorHandler { get; set; }

        public StructEventBus() { }

        public IDisposable Subscribe<TEvent>(Action<TEvent> handler) where TEvent : struct
        {
            if (handler == null) throw new ArgumentNullException(nameof(handler));
            var key = typeof(TEvent);
            if (!_channels.TryGetValue(key, out var raw))
            {
                raw = new Channel<TEvent>(this);
                _channels[key] = raw;
            }
            return ((Channel<TEvent>)raw).Add(handler);
        }

        public void Publish<TEvent>(in TEvent evt) where TEvent : struct
        {
            if (_channels.TryGetValue(typeof(TEvent), out var raw))
                ((Channel<TEvent>)raw).Publish(in evt);
        }

        private interface IChannel { }

        private sealed class Channel<TEvent> : IChannel where TEvent : struct
        {
            private readonly List<Action<TEvent>> _handlers = new List<Action<TEvent>>(8);
            private readonly StructEventBus _owner;
            private int _publishDepth;
            private bool _hasTombstones;

            public Channel(StructEventBus owner) => _owner = owner;

            public IDisposable Add(Action<TEvent> handler)
            {
                _handlers.Add(handler);
                return new Subscription(this, handler);
            }

            public void Publish(in TEvent evt)
            {
                var count = _handlers.Count;
                _publishDepth++;
                try
                {
                    for (var i = 0; i < count; i++)
                    {
                        var h = _handlers[i];
                        if (h == null) continue;
                        try { h(evt); }
                        catch (Exception ex) { _owner.ErrorHandler?.Invoke(ex); }
                    }
                }
                finally
                {
                    _publishDepth--;
                    if (_publishDepth == 0 && _hasTombstones)
                    {
                        for (var i = _handlers.Count - 1; i >= 0; i--)
                            if (_handlers[i] == null) _handlers.RemoveAt(i);
                        _hasTombstones = false;
                    }
                }
            }

            private void Remove(Action<TEvent> handler)
            {
                var idx = _handlers.IndexOf(handler);
                if (idx < 0) return;
                if (_publishDepth > 0)
                {
                    _handlers[idx] = null;
                    _hasTombstones = true;
                }
                else
                {
                    _handlers.RemoveAt(idx);
                }
            }

            private sealed class Subscription : IDisposable
            {
                private Channel<TEvent> _channel;
                private Action<TEvent> _handler;

                public Subscription(Channel<TEvent> channel, Action<TEvent> handler)
                {
                    _channel = channel;
                    _handler = handler;
                }

                public void Dispose()
                {
                    _channel?.Remove(_handler);
                    _channel = null;
                    _handler = null;
                }
            }
        }
    }
}

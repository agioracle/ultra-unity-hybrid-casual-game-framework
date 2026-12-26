using System;
using System.Collections.Generic;
using HCGF.Contracts.Lifecycle;

namespace HCGF.Runtime.Events
{
    /// <summary>
    /// Zero-allocation post-commit struct event bus (steady-state publish allocates 0 bytes).
    /// Supports re-entrant unsubscribe safely via deferred compaction and isolates listener exceptions.
    /// </summary>
    [HCGF.Contracts.Modules.Preserve]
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
            private readonly List<Subscription> _handlers = new List<Subscription>(8);
            private readonly StructEventBus _owner;
            private int _publishDepth;
            private bool _hasTombstones;

            public Channel(StructEventBus owner) => _owner = owner;

            public IDisposable Add(Action<TEvent> handler)
            {
                var subscription = new Subscription(this, handler);
                _handlers.Add(subscription);
                return subscription;
            }

            public void Publish(in TEvent evt)
            {
                var count = _handlers.Count;
                _publishDepth++;
                try
                {
                    for (var i = 0; i < count; i++)
                    {
                        var h = _handlers[i]?.Handler;
                        if (h == null) continue;
                        try { h(evt); }
                        catch (Exception ex)
                        {
                            try { _owner.ErrorHandler?.Invoke(ex); }
                            catch (Exception) { /* Diagnostics cannot interrupt delivery. */ }
                        }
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

            private void Remove(Subscription subscription)
            {
                var idx = _handlers.IndexOf(subscription);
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
                public Action<TEvent> Handler { get; private set; }

                public Subscription(Channel<TEvent> channel, Action<TEvent> handler)
                {
                    _channel = channel;
                    Handler = handler;
                }

                public void Dispose()
                {
                    _channel?.Remove(this);
                    _channel = null;
                    Handler = null;
                }
            }
        }
    }
}

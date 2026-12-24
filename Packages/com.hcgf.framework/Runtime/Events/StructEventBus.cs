using System;
using System.Collections.Generic;
using HCGF.Contracts.Lifecycle;

namespace HCGF.Runtime.Events
{
    /// <summary>
    /// Zero-allocation post-commit struct event bus (steady-state publish allocates 0 bytes).
    /// </summary>
    public sealed class StructEventBus : IEventBus
    {
        private readonly Dictionary<Type, IChannel> _channels = new Dictionary<Type, IChannel>();

        public IDisposable Subscribe<TEvent>(Action<TEvent> handler) where TEvent : struct
        {
            if (handler == null) throw new ArgumentNullException(nameof(handler));
            var key = typeof(TEvent);
            if (!_channels.TryGetValue(key, out var raw))
            {
                raw = new Channel<TEvent>();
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

            public IDisposable Add(Action<TEvent> handler)
            {
                _handlers.Add(handler);
                return new Subscription(this, handler);
            }

            public void Publish(in TEvent evt)
            {
                for (var i = 0; i < _handlers.Count; i++)
                    _handlers[i](evt);
            }

            private void Remove(Action<TEvent> handler) => _handlers.Remove(handler);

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

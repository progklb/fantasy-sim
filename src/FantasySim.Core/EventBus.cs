using System;
using System.Collections.Generic;

namespace FantasySim.Core
{
    /// <summary>Marker for anything published on the event bus.</summary>
    public interface ISimEvent
    {
        long Tick { get; }
    }

    /// <summary>
    /// Simple synchronous publish/subscribe hub. Systems publish what happened, while observers
    /// (chronicle, statistics, a UI, a Unity bridge) subscribe without the publishers knowing about them.
    /// </summary>
    public sealed class EventBus
    {
        private readonly Dictionary<Type, List<Delegate>> _handlers = new Dictionary<Type, List<Delegate>>();
        private readonly List<Action<ISimEvent>> _catchAll = new List<Action<ISimEvent>>();

        public IDisposable Subscribe<T>(Action<T> handler) where T : ISimEvent
        {
            if (!_handlers.TryGetValue(typeof(T), out var list))
            {
                list = new List<Delegate>();
                _handlers[typeof(T)] = list;
            }
            list.Add(handler);
            return new Subscription(() => list.Remove(handler));
        }

        /// <summary>Receive every event regardless of type.</summary>
        public IDisposable SubscribeAll(Action<ISimEvent> handler)
        {
            _catchAll.Add(handler);
            return new Subscription(() => _catchAll.Remove(handler));
        }

        public void Publish<T>(T evt) where T : ISimEvent
        {
            if (_handlers.TryGetValue(typeof(T), out var list))
            {
                // Copy so handlers may unsubscribe while being invoked.
                var snapshot = list.ToArray();
                foreach (var d in snapshot) ((Action<T>)d)(evt);
            }
            if (_catchAll.Count > 0)
            {
                foreach (var h in _catchAll.ToArray()) h(evt);
            }
        }

        private sealed class Subscription : IDisposable
        {
            private Action? _dispose;
            public Subscription(Action dispose) { _dispose = dispose; }
            public void Dispose() { _dispose?.Invoke(); _dispose = null; }
        }
    }
}

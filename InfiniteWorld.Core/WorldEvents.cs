using System;
using System.Collections.Generic;
using System.Threading;

namespace InfiniteWorld.Core
{
    /// <summary>Synchronous snapshot dispatch. Publish outside manager locks; handlers must not synchronously wait on pending acquisitions.</summary>
    public sealed class WorldEvents : IWorldEvents
    {
        private readonly object gate = new object();
        private readonly List<Subscription> listeners = new List<Subscription>();
        private readonly IWorldLog log;
        public WorldEvents(IWorldLog log) { this.log = log ?? throw new ArgumentNullException("log"); }
        public IDisposable Subscribe(IWorldEventListener listener)
        {
            if (listener == null) throw new ArgumentNullException("listener");
            var subscription = new Subscription(this, listener);
            lock (gate) listeners.Add(subscription);
            return subscription;
        }
        public void Publish(WorldEvent message)
        {
            if (message == null) throw new ArgumentNullException("message");
            Subscription[] snapshot; lock (gate) snapshot = listeners.ToArray();
            foreach (var item in snapshot)
            {
                try { item.Listener.OnWorldEvent(message); }
                catch (Exception ex) { try { log.Error("IWE event listener failed: " + message.Kind, ex); } catch { /* Logging must not break lifecycle. */ } }
            }
        }
        private sealed class Subscription : IDisposable
        {
            private WorldEvents owner;
            public readonly IWorldEventListener Listener;
            public Subscription(WorldEvents owner, IWorldEventListener listener) { this.owner = owner; Listener = listener; }
            public void Dispose()
            {
                var previous = Interlocked.Exchange(ref owner, null);
                if (previous != null) lock (previous.gate) previous.listeners.Remove(this);
            }
        }
    }
}

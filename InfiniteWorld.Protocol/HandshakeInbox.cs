using System;
using System.Collections.Concurrent;
using System.Threading;
using InfiniteWorld.Core;

namespace InfiniteWorld.Protocol
{
    /// <summary>Bounded cross-thread handoff. Only the game-thread consumer may invoke native callbacks.</summary>
    public sealed class HandshakeInbox
    {
        private sealed class Message
        {
            public CompatibilityIdentity Identity;
            public bool Response;
            public object Context;
        }
        private readonly ConcurrentQueue<Message> messages=new ConcurrentQueue<Message>();
        private readonly int capacity;
        private int reserved;
        public HandshakeInbox(int capacity=128){if(capacity<1)throw new ArgumentOutOfRangeException("capacity");this.capacity=capacity;}
        public bool Enqueue(CompatibilityIdentity identity,bool response,object context)
        {
            if(identity==null)throw new ArgumentNullException("identity");
            if(Interlocked.Increment(ref reserved)>capacity){Interlocked.Decrement(ref reserved);return false;}
            messages.Enqueue(new Message{Identity=identity,Response=response,Context=context});return true;
        }
        public int Drain(Action<CompatibilityIdentity,bool,object> handler,int budget=16)
        {
            if(handler==null)throw new ArgumentNullException("handler");if(budget<1)throw new ArgumentOutOfRangeException("budget");
            Message message;int count=0;
            while(count<budget && messages.TryDequeue(out message)){Interlocked.Decrement(ref reserved);count++;handler(message.Identity,message.Response,message.Context);}
            return count;
        }
        public void Clear(){Message ignored;while(messages.TryDequeue(out ignored))Interlocked.Decrement(ref reserved);}
    }
}

using System;
using InfiniteWorld.Core;

namespace InfiniteWorld.Protocol
{
    /// <summary>Bounded cross-thread handoff. Only the game-thread consumer may invoke native callbacks. One connection cannot fill it for the others.</summary>
    public sealed class HandshakeInbox
    {
        private struct Message{public CompatibilityIdentity Identity;public bool Response;}
        private readonly PeerInbox<object,Message> messages;
        public HandshakeInbox(int capacity=128,int perPeer=4){messages=new PeerInbox<object,Message>(capacity,perPeer,capacity);}
        public bool Enqueue(CompatibilityIdentity identity,bool response,object context)
        {
            if(identity==null)throw new ArgumentNullException("identity");
            return messages.Enqueue(context,new Message{Identity=identity,Response=response});
        }
        public int Drain(Action<CompatibilityIdentity,bool,object> handler,int budget=16)
        {
            if(handler==null)throw new ArgumentNullException("handler");if(budget<1)throw new ArgumentOutOfRangeException("budget");
            Message message;object context;int count=0;
            while(count<budget && messages.TryTake(out context,out message)){count++;handler(message.Identity,message.Response,context);}
            return count;
        }
        public void Forget(object context){messages.Forget(context);}
        public void Clear(){messages.Clear();}
    }
}

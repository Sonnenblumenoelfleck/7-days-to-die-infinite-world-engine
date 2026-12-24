using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using InfiniteWorld.Core;
/// <summary>Server interest model under extreme movement: 16 distant players, random teleports, disconnects. No game, no network.</summary>
static class ServerStreamingTests
{
 static int checks,failures;static void Check(bool ok,string what){checks++;if(!ok&&failures++<20)Console.WriteLine("  FAIL "+what);}
 static decimal Priority(ChunkCoordinate c,Dictionary<string,int[]> heading,Dictionary<string,ChunkCoordinate> at){decimal best=decimal.MaxValue;foreach(var a in at){decimal x=(decimal)c.X-a.Value.X,z=(decimal)c.Z-a.Value.Z;best=Math.Min(best,(Math.Abs(x)+Math.Abs(z))*4-Math.Sign(x)*heading[a.Key][0]-Math.Sign(z)*heading[a.Key][1]);}return best;}
 static int Main()
 {
  var random=new Random(1);var world=new IweInfiniteWorld("w",1,"p");var at=new Dictionary<string,ChunkCoordinate>();var heading=new Dictionary<string,int[]>();var tokens=new Dictionary<string,Guid>();
  Func<long> far=()=>{switch(random.Next(5)){case 0:return random.Next(-4096,4096);case 1:return (random.Next(2)==0?-1:1)*(NativeCoordinateWindow.NativeBlockLimit-random.Next(0,64)-1L);case 2:return ((long)random.Next()<<31)*(random.Next(2)*2-1);case 3:return random.Next(2)==0?long.MaxValue:long.MinValue;default:return random.Next(int.MinValue,int.MaxValue);}};
  for(int step=0;step<3000;step++)
  {
   string id="p"+random.Next(16);
   if(at.ContainsKey(id)&&random.Next(12)==0){world.RemoveActor(id);at.Remove(id);heading.Remove(id);tokens.Remove(id);}
   else{var p=new WorldPosition(far(),far());if(!at.ContainsKey(id))tokens[id]=world.ConnectActor(id,p,"w","p");int hx=random.Next(-1,2),hz=random.Next(-1,2);world.SetActor(id,p,hx,hz);at[id]=IweInfiniteWorld.ChunkAt(p);heading[id]=new[]{hx,hz};}
   Check(world.DesiredCount<=at.Count*49,"interest stays bounded "+world.DesiredCount);if(step%20!=0)continue;
   var desired=world.Desired();var set=new HashSet<ChunkCoordinate>(desired);Check(set.Count==desired.Length&&desired.Length==world.DesiredCount,"no chunk is wanted twice");
   foreach(var a in at.Values)Check(set.Contains(a),"every player's own chunk is wanted");Check(desired.All(c=>at.Values.Any(a=>Math.Abs((decimal)a.X-c.X)<=3&&Math.Abs((decimal)a.Z-c.Z)<=3)),"nothing is kept for places left behind");
   for(int i=1;i<desired.Length;i++){decimal u=Priority(desired[i-1],heading,at),v=Priority(desired[i],heading,at);if(u>v||u==v&&(desired[i-1].X>desired[i].X||desired[i-1].X==desired[i].X&&desired[i-1].Z>desired[i].Z)){Check(false,"nearest first at "+i);break;}}
   foreach(var c in desired){int x,z;if(world.NativeWindow.TryProject(c,out x,out z))Check(x==c.X&&z==c.Z&&x>=short.MinValue&&x<=short.MaxValue&&z>=short.MinValue&&z<=short.MaxValue,"native index without wrap");world.Observe(c,true);}
   Check(world.ReadyCount==world.DesiredCount,"ready follows interest");
  }
  // A lease ends with the place it was given for.
  var single=new IweInfiniteWorld("w",1,"p");var token=single.ConnectActor("a",new WorldPosition(8,8),"w","p");foreach(var c in single.Desired())single.Observe(c,true);Check(single.Confirm("a",token,1,1,new ChunkCoordinate(0,0),true,1000)&&single.Allows("a",new WorldPosition(8,8),1500),"lease granted");
  single.SetActor("a",new WorldPosition(400000,-400000));Check(!single.Allows("a",new WorldPosition(400000,-400000),1500)&&!single.Allows("a",new WorldPosition(8,8),1500),"lease does not survive a teleport");Check(!single.Confirm("a",token,1,2,new ChunkCoordinate(0,0),true,1600),"old centre is refused");
  // Same people, same place: what the server repeats four times per second.
  var busy=new IweInfiniteWorld("w",1,"p");for(int i=0;i<16;i++)busy.ConnectActor("b"+i,new WorldPosition(i*10000,-i*10000),"w","p");Action tick=()=>{for(int i=0;i<16;i++)busy.SetActor("b"+i,new WorldPosition(i*10000,-i*10000));busy.Desired();};for(int i=0;i<20;i++)tick();var clock=Stopwatch.StartNew();for(int i=0;i<50;i++)tick();double still=clock.Elapsed.TotalMilliseconds/50;
  int shift=0;Action walk=()=>{shift+=16;for(int i=0;i<16;i++)busy.SetActor("b"+i,new WorldPosition(i*10000+shift,-i*10000));busy.Desired();};for(int i=0;i<20;i++)walk();clock.Restart();for(int i=0;i<50;i++)walk();double moving=clock.Elapsed.TotalMilliseconds/50;
  Console.WriteLine("server interest 16 players: standing="+still.ToString("0.00")+"ms walking="+moving.ToString("0.00")+"ms per tick");Console.WriteLine((failures==0?"PASS":"FAIL")+" server streaming model checks="+checks);return failures==0?0:1;
 }
}

using System;using System.Collections.Generic;using System.Globalization;using System.IO;using System.Linq;using System.Text;
namespace InfiniteWorld.Core
{
 /// <summary>
 /// Settings of light, heating networks and body temperature, one small text per saved game. Each part has its own switch and is off until somebody
 /// switches it on. All parts need active seasons, because the temperature of the country comes from there.
 /// </summary>
 public sealed class ClimateRules
 {
  private const string Header="IWE-CLIMATE-1";public readonly bool Light,Networks,Survival;public readonly long Revision;
  public ClimateRules(bool light=false,bool networks=false,bool survival=false,long revision=0){if(revision<0)throw new ArgumentOutOfRangeException("revision");Light=light;Networks=networks;Survival=survival;Revision=revision;}
  private static int Bit(bool b){return b?1:0;}private static string Check(string body){byte[] b=Encoding.UTF8.GetBytes(body);return BitConverter.ToString(AtomicFile.Hash(b,0,b.Length),0,16).Replace("-","").ToLowerInvariant();}
  public string Text{get{string b=string.Format(CultureInfo.InvariantCulture,"{0}\nlight={1}\nnetworks={2}\nsurvival={3}\nrevision={4}\n",Header,Bit(Light),Bit(Networks),Bit(Survival),Revision);return b+"check="+Check(b)+"\n";}}
  public static ClimateRules Parse(string text)
  {
   try
   {
    int at=text==null||text.Length>2048?-1:text.LastIndexOf("check=",StringComparison.Ordinal);if(at<0||!text.StartsWith(Header+"\n",StringComparison.Ordinal))throw new InvalidDataException("version");if(text.Substring(at)!="check="+Check(text.Substring(0,at))+"\n")throw new InvalidDataException("checksum");
    var v=text.Substring(0,at).Split('\n').Skip(1).Where(l=>l.Length>0).Select(l=>l.Split('=')).ToDictionary(p=>p[0],p=>p[1]);if(v.Count!=4)throw new InvalidDataException("fields");Func<string,bool> bit=k=>{if(v[k]!="0"&&v[k]!="1")throw new InvalidDataException(k);return v[k]=="1";};
    return new ClimateRules(bit("light"),bit("networks"),bit("survival"),long.Parse(v["revision"],NumberStyles.None,CultureInfo.InvariantCulture));
   }
   catch(Exception e)when(!(e is InvalidDataException)&&!(e is OutOfMemoryException)){throw new InvalidDataException("Climate rules are damaged: "+e.GetType().Name,e);}
  }
 }
 /// <summary>What players have set and what must not jump when the server starts again: thermostats, closed valves, warm rooms, body temperatures.</summary>
 public sealed class ClimateState
 {
  private const int Magic=0x31435749,Limit=65536;public readonly Dictionary<PlantSpot,double> Targets=new Dictionary<PlantSpot,double>();public readonly HashSet<PlantSpot> Closed=new HashSet<PlantSpot>();public readonly Dictionary<string,Body> Bodies=new Dictionary<string,Body>(StringComparer.Ordinal);
  public struct Warmth{public PlantSpot At;public double Temperature;public ulong World;}public readonly List<Warmth> Rooms=new List<Warmth>();
  private static void Put(BinaryWriter w,PlantSpot p){w.Write(p.X);w.Write(p.Y);w.Write(p.Z);}private static PlantSpot Spot(BinaryReader r){int x=r.ReadInt32(),y=r.ReadInt32(),z=r.ReadInt32();return new PlantSpot(x,y,z);}
  public byte[] Snapshot()
  {
   using(var s=new MemoryStream())using(var w=new BinaryWriter(s)){w.Write(Magic);w.Write(Targets.Count);foreach(var t in Targets){Put(w,t.Key);w.Write(t.Value);}w.Write(Closed.Count);foreach(var c in Closed)Put(w,c);w.Write(Rooms.Count);foreach(var r in Rooms){Put(w,r.At);w.Write(r.Temperature);w.Write(r.World);}w.Write(Bodies.Count);foreach(var b in Bodies){w.Write(b.Key);b.Value.Write(w);}w.Flush();byte[] body=s.ToArray();w.Write(AtomicFile.Hash(body,0,body.Length));w.Flush();return s.ToArray();}
  }
  private static int Count(BinaryReader r){int n=r.ReadInt32();if(n<0||n>Limit)throw new InvalidDataException("Climate state has an unknown form");return n;}private static double Real(BinaryReader r,double low,double high){double v=r.ReadDouble();if(!(v>=low&&v<=high))throw new InvalidDataException("Climate state has impossible values");return v;}
  public static ClimateState Read(byte[] bytes)
  {
   if(bytes==null||bytes.Length<52||!AtomicFile.Same(AtomicFile.Hash(bytes,0,bytes.Length-32),bytes,bytes.Length-32))throw new InvalidDataException("Climate state is damaged");
   try{using(var r=new BinaryReader(new MemoryStream(bytes,0,bytes.Length-32))){if(r.ReadInt32()!=Magic)throw new InvalidDataException("Climate state has an unknown form");var c=new ClimateState();for(int i=Count(r);i>0;i--){var p=Spot(r);c.Targets[p]=Real(r,ClimateController.LowestTarget,ClimateController.HighestTarget);}for(int i=Count(r);i>0;i--)c.Closed.Add(Spot(r));for(int i=Count(r);i>0;i--)c.Rooms.Add(new Warmth{At=Spot(r),Temperature=Real(r,-100,100),World=r.ReadUInt64()});for(int i=Count(r);i>0;i--){string id=r.ReadString();c.Bodies[id]=Body.Read(r);}return c;}}
   catch(EndOfStreamException e){throw new InvalidDataException("Climate state ends too early",e);}
  }
 }
 public interface IClimateStore{ClimateRules LoadRules(out bool recovered);void SaveRules(ClimateRules rules);ClimateState LoadState(out bool recovered);void SaveState(byte[] bytes);}
 public sealed class ClimateFiles:IClimateStore
 {
  private readonly string rules,state;public ClimateFiles(string folder){rules=Path.Combine(folder,"climate.txt");state=Path.Combine(folder,"climate-state.bin");}private static ClimateRules Rules(byte[] b){return ClimateRules.Parse(Encoding.UTF8.GetString(b));}
  public ClimateRules LoadRules(out bool recovered){return FarmFiles.Load(rules,Rules,out recovered);}public void SaveRules(ClimateRules r){FarmFiles.Save(rules,Encoding.UTF8.GetBytes(r.Text),Rules);}
  public ClimateState LoadState(out bool recovered){return FarmFiles.Load(state,ClimateState.Read,out recovered);}public void SaveState(byte[] bytes){FarmFiles.Save(state,bytes,ClimateState.Read);}
 }
 /// <summary>Keeps nothing: rules are off and stay in memory only.</summary>
 internal sealed class NoClimateStore:IClimateStore{public ClimateRules LoadRules(out bool r){r=false;return null;}public void SaveRules(ClimateRules r){}public ClimateState LoadState(out bool r){r=false;return null;}public void SaveState(byte[] b){}}
}

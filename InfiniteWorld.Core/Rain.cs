using System;using System.Collections.Generic;using System.IO;using System.Linq;
namespace InfiniteWorld.Core
{
 /// <summary>One rain in one biome, in world time.</summary>
 public sealed class RainSpell
 {
  public ulong Begin,End;/// <summary>Millimetres, which are litres for one block of ground.</summary>
  public double Amount;/// <summary>Strongest rate in millimetres per world hour.</summary>
  public double Peak;/// <summary>Moment from which it counted as sufficient; 0 while it was not.</summary>
  public ulong Enough;public double Hours{get{return (End-Begin)/1000.0;}}
 }
 /// <summary>
 /// Rain of every biome as the server made it, and what it means for plants in the open. Only the time of the game counts, so a pause or a stopped
 /// server dries nothing out. Nothing is stored per chunk or plant.
 /// </summary>
 public sealed class RainLog
 {
  public const int Biomes=5,Kept=64;public const double UsualMinimum=3;
  /// <summary>Factors after less than three, four and five days without sufficient rain, and from then on.</summary>
  public static readonly double[] Factors={1,.75,.5,.25};public const int DryFrom=3;public const ulong Day=24000;
  // A short gap does not end a rain. A larger step of the clock than this is a time set by an administrator.
  private const ulong Gap=1000,Jump=12000;
  private readonly List<RainSpell>[] spells=Enumerable.Range(0,Biomes).Select(i=>new List<RainSpell>()).ToArray();private readonly ulong[] since=new ulong[Biomes];private ulong seen;
  /// <summary>False until the first look. From then on every biome counts as just watered, so no field is dry because nobody has kept a record.</summary>
  public bool Started{get;private set;}
  public IList<RainSpell> Spells(SeasonBiome b){return spells[(int)b];}
  /// <summary>Visible rain begins at 30 percent of the weather of the game. Light rain is about 4, heavy rain about 10 millimetres per world hour.</summary>
  public static double Rate(double precipitation){return precipitation<.3?0:1+12*(Math.Min(1,precipitation)-.3)/.7;}
  /// <summary>rate: millimetres per world hour now, by biome. Snow is none.</summary>
  public void Track(ulong world,Func<SeasonBiome,double> rate,double minimum)
  {
   if(!Started){Started=true;seen=world;for(int i=0;i<Biomes;i++)since[i]=world;return;}
   if(world<seen){Rewind(world);seen=world;return;}ulong step=world-seen;if(step==0)return;ulong from=seen;seen=world;if(step>Jump)return;
   for(int i=0;i<Biomes;i++)
   {
    double mm=rate((SeasonBiome)i);if(!(mm>0))continue;var l=spells[i];var s=l.Count>0?l[l.Count-1]:null;if(s==null||from>s.End+Gap){if(l.Count>=Kept)l.RemoveAt(0);l.Add(s=new RainSpell{Begin=from});}
    s.End=world;s.Amount+=mm*step/1000;s.Peak=Math.Max(s.Peak,mm);if(s.Enough==0&&s.Amount>=minimum)s.Enough=world;
   }
  }
  /// <summary>The clock was set back. What has not happened yet is forgotten.</summary>
  private void Rewind(ulong world)
  {
   for(int i=0;i<Biomes;i++){var l=spells[i];l.RemoveAll(s=>s.Begin>=world);if(l.Count>0){var s=l[l.Count-1];if(s.End>world){s.Amount*=(world-s.Begin)/(double)(s.End-s.Begin);s.End=world;if(s.Enough>world)s.Enough=0;}}since[i]=Math.Min(since[i],world);}
  }
  /// <summary>The rules were off for a while. Nobody knows what fell since then, so every field counts as just watered.</summary>
  public void Resume(ulong world){Started=true;seen=world;for(int i=0;i<Biomes;i++)since[i]=world;}
  /// <summary>Last moment up to this one at which the ground was fully wet.</summary>
  public ulong LastWet(SeasonBiome b,ulong world)
  {
   if(!Started)return world;var l=spells[(int)b];ulong wet=since[(int)b];for(int i=l.Count-1;i>=0;i--)if(l[i].Enough>0&&l[i].Enough<=world){wet=Math.Max(wet,l[i].End);break;}return Math.Min(world,wet);
  }
  public double Days(SeasonBiome b,ulong world){return (world-LastWet(b,world))/(double)Day;}
  /// <summary>Full for three days, then a quarter less each day, never below a quarter.</summary>
  public static double Curve(double days){return days<DryFrom?Factors[0]:days<DryFrom+1?Factors[1]:days<DryFrom+2?Factors[2]:Factors[3];}
  public double Factor(SeasonBiome b,ulong world){return Curve(Days(b,world));}
  public bool Raining(SeasonBiome b){var l=spells[(int)b];return l.Count>0&&seen<=l[l.Count-1].End;}
  /// <summary>Millimetres between two moments.</summary>
  public double Amount(SeasonBiome b,ulong from,ulong to){double mm=0;var l=spells[(int)b];for(int i=l.Count-1;i>=0&&l[i].End>from;i--){var s=l[i];if(s.Begin>=to||s.End==s.Begin)continue;mm+=s.Amount*(Math.Min(to,s.End)-Math.Max(from,s.Begin))/(s.End-s.Begin);}return mm;}
  /// <summary>Next moment after this one at which the factor changes, as far as it is known.</summary>
  public ulong NextTurn(SeasonBiome b,ulong world)
  {
   ulong next=ulong.MaxValue;if(!Started)return next;foreach(var s in spells[(int)b])if(s.Enough>world)next=Math.Min(next,s.Enough);ulong last=LastWet(b,world);for(int d=DryFrom;d<=DryFrom+2;d++)if(last+(ulong)d*Day>world){next=Math.Min(next,last+(ulong)d*Day);break;}return next;
  }
  internal void Write(BinaryWriter w){w.Write(Started);w.Write(seen);for(int i=0;i<Biomes;i++){w.Write(since[i]);w.Write(spells[i].Count);foreach(var s in spells[i]){w.Write(s.Begin);w.Write(s.End);w.Write(s.Amount);w.Write(s.Peak);w.Write(s.Enough);}}}
  internal static RainLog Read(BinaryReader r)
  {
   var l=new RainLog{Started=r.ReadBoolean()};l.seen=r.ReadUInt64();for(int i=0;i<Biomes;i++){l.since[i]=r.ReadUInt64();int n=r.ReadInt32();if(n<0||n>Kept)throw new InvalidDataException("Rain");for(int k=0;k<n;k++){var s=new RainSpell{Begin=r.ReadUInt64(),End=r.ReadUInt64(),Amount=r.ReadDouble(),Peak=r.ReadDouble(),Enough=r.ReadUInt64()};if(s.End<s.Begin||!(s.Amount>=0&&s.Amount<1e9)||!(s.Peak>=0&&s.Peak<1e6))throw new InvalidDataException("Rain");l.spells[i].Add(s);}}return l;
  }
 }
 /// <summary>
 /// Water in the ground of one plant that has a roof or a sprinkler above it. 1 is full, twelve litres. Kept as a short history, so a plant whose
 /// chunk was not loaded gets for every hour the water it really had.
 /// </summary>
 public sealed class Soil
 {
  public const double Litres=12,FullHours=144;public const int Points=24;/// <summary>Below this the plant gets less than it needs.</summary>
  public const double Moist=.5,Dust=.04;
  public PlantSpot At;public SeasonBiome Biome;/// <summary>No rain reaches it.</summary>
  public bool Covered;public double Need=1;/// <summary>World time when a plant here was last looked at.</summary>
  public ulong Used;private readonly List<KeyValuePair<ulong,double>> past=new List<KeyValuePair<ulong,double>>();
  public Soil(PlantSpot at,ulong world,double moisture){At=at;past.Add(new KeyValuePair<ulong,double>(world,Clamp(moisture)));Used=world;}
  private static double Clamp(double v){return v>1?1:v>0?v:0;}
  public ulong World{get{return past[past.Count-1].Key;}}public double Moisture{get{return past[past.Count-1].Value;}}public static double Factor(double moisture){return Math.Min(1,moisture/Moist);}
  /// <summary>Use of a full soil per world hour. Heat dries it out faster; frozen ground hardly loses anything.</summary>
  public static double Loss(double need,double temperature){return need*Math.Max(.1,Math.Min(2.5,.4+temperature*.03))/FullHours;}
  public double When(ulong world){int i=past.Count-1;if(world>=past[i].Key)return past[i].Value;while(i>0&&past[i-1].Key>world)i--;if(i==0)return past[0].Value;var a=past[i-1];var b=past[i];return a.Value+(b.Value-a.Value)*(world-a.Key)/(b.Key-a.Key);}
  /// <summary>A new state. Points on one line are joined, so a soil that is kept wet needs two.</summary>
  public void Set(ulong world,double moisture)
  {
   moisture=Clamp(moisture);int n=past.Count;if(world<past[n-1].Key){past.Clear();past.Add(new KeyValuePair<ulong,double>(world,moisture));return;}if(world==past[n-1].Key){past[n-1]=new KeyValuePair<ulong,double>(world,moisture);return;}
   if(n>1){var a=past[n-2];var b=past[n-1];double line=a.Value+(moisture-a.Value)*(b.Key-a.Key)/(world-a.Key);if(Math.Abs(line-b.Value)<.002){past[n-1]=new KeyValuePair<ulong,double>(world,moisture);return;}}if(n>=Points)past.RemoveAt(0);past.Add(new KeyValuePair<ulong,double>(world,moisture));
  }
  /// <summary>The same place after the clock was set back.</summary>
  public void Rewind(ulong world){double m=When(world);past.RemoveAll(p=>p.Key>=world);past.Add(new KeyValuePair<ulong,double>(world,m));if(Used>world)Used=world;}
  internal void Write(BinaryWriter w){w.Write(At.X);w.Write(At.Y);w.Write(At.Z);w.Write((byte)Biome);w.Write(Covered);w.Write(Need);w.Write(Used);w.Write((byte)past.Count);foreach(var p in past){w.Write(p.Key);w.Write((float)p.Value);}}
  internal static Soil Read(BinaryReader r)
  {
   var s=new Soil(new PlantSpot(r.ReadInt32(),r.ReadInt32(),r.ReadInt32()),0,0);byte biome=r.ReadByte();s.Biome=(SeasonBiome)biome;s.Covered=r.ReadBoolean();s.Need=r.ReadDouble();s.Used=r.ReadUInt64();int n=r.ReadByte();if(biome>=RainLog.Biomes||n<1||n>Points||!(s.Need>=0&&s.Need<100))throw new InvalidDataException("Soil");s.past.Clear();ulong last=0;
   for(int i=0;i<n;i++){ulong w=r.ReadUInt64();double m=r.ReadSingle();if(i>0&&w<=last||!(m>=0&&m<=1))throw new InvalidDataException("Soil");last=w;s.past.Add(new KeyValuePair<ulong,double>(w,m));}return s;
  }
 }
}

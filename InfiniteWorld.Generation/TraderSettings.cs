using System;using System.Collections.Generic;using System.Globalization;using System.Linq;using System.Text;using System.Text.RegularExpressions;
namespace InfiniteWorld.Generation
{
 public enum TraderDensity{Few,Normal,Many}
 /// <summary>One trader place of the installed game, read from its own files by tools/trader_catalogue.py. IWE knows no trader names itself.</summary>
 public sealed class TraderPrefab
 {
  public readonly string Name,Tags,QuestTags,Biomes,Npc;public readonly int Width,Height,Depth,Tier,North,YOffset;public readonly PrefabRoadMarker[] Exits;
  /// <summary>One per rotation. The ground of the place is planned as a level area; the blocks come from the game.</summary>
  public readonly VanillaPrefabDescriptor[] Rotations;
  private static readonly Regex name=new Regex("^[A-Za-z0-9_]{1,64}$",RegexOptions.CultureInvariant),text=new Regex("^[A-Za-z0-9_, ]{0,160}$",RegexOptions.CultureInvariant);
  public TraderPrefab(string line,int firstIndex)
  {
   var f=line.Split('|');if(f.Length!=13)throw new ArgumentException("Trader record needs 13 fields");Name=f[0];Tags=f[1];QuestTags=f[2];Biomes=f[10];Npc=f[11];
   if(!name.IsMatch(Name)||Npc!=""&&!name.IsMatch(Npc)||!text.IsMatch(Tags)||!text.IsMatch(QuestTags)||!text.IsMatch(Biomes))throw new ArgumentException("Trader record contains unexpected characters");
   Width=N(f[3],8,160);Height=N(f[4],1,120);Depth=N(f[5],8,160);Tier=N(f[6],0,10);North=N(f[7],0,3);YOffset=N(f[8],-32,0);if(f[9]!="level")throw new ArgumentException("Unknown trader ground "+f[9]);
   Exits=f[12]==""?new PrefabRoadMarker[0]:f[12].Split(';').Select(m=>{var v=m.Split(',').Select(n=>N(n,-160,160)).ToArray();if(v.Length!=6||v[3]<1||v[4]<1||v[5]<1)throw new ArgumentException("Trader road marker");return new PrefabRoadMarker(v[0],v[1],v[2],v[3],v[4],v[5]);}).ToArray();
   var access=new PrefabAccessRecord(Width,Depth,false,Exits.Length>0?Exits:new[]{Front()});
   Rotations=Enumerable.Range(0,4).Select(r=>{int w=r%2==0?Width:Depth,d=r%2==0?Depth:Width;return new VanillaPrefabDescriptor(Name,Tags,QuestTags,w,Height,d,Tier,r,North,0,0,Level(w,d),"Trader",YOffset,Biomes,"",false,access,firstIndex+r);}).ToArray();
  }
  /// <summary>True if the prefab names no road marker, so that the middle of its front is used.</summary>
  public bool DerivedEntrance{get{return Exits.Length==0;}}
  // The front looks to the side that RotationToFaceNorth turns north, as for all other buildings.
  private PrefabRoadMarker Front(){int side=(North+2)&3,y=-YOffset;switch(side){case 0:return new PrefabRoadMarker(Width/2-2,y,0,4,1,1);case 1:return new PrefabRoadMarker(0,y,Depth/2-2,1,1,4);case 2:return new PrefabRoadMarker(Width/2-2,y,Depth-1,4,1,1);default:return new PrefabRoadMarker(Width-1,y,Depth/2-2,1,1,4);}}
  private string Level(int w,int d){var b=new byte[w*d*2];for(int i=0;i<b.Length;i+=2){b[i]=(byte)-YOffset;b[i+1]=255;}return Convert.ToBase64String(b);}
  private static int N(string s,int low,int high){int n;if(!int.TryParse(s,NumberStyles.AllowLeadingSign,CultureInfo.InvariantCulture,out n)||n<low||n>high)throw new ArgumentException("Trader record number "+s);return n;}
  public bool Allows(AdvancedBiome biome){if(string.IsNullOrWhiteSpace(Biomes))return true;string wanted=names[(int)biome];return Biomes.Split(',').Any(b=>b.Trim()==wanted);}
  // Order of AdvancedBiome, names of the game.
  private static readonly string[] names={"pine_forest","desert","snow","wasteland","burnt_forest"};
  public string Canonical{get{return string.Join("|",new[]{Name,Tags,QuestTags,I(Width),I(Height),I(Depth),I(Tier),I(North),I(YOffset),"level",Biomes,Npc,string.Join(";",Exits.Select(m=>string.Join(",",new[]{m.X,m.Y,m.Z,m.Width,m.Height,m.Depth}.Select(I))))});}}
  private static string I(int n){return n.ToString(CultureInfo.InvariantCulture);}
 }
 /// <summary>What a world was created with. It is part of the world profile and never changes afterwards. Worlds without it have no planned traders.</summary>
 public sealed class TraderSettings
 {
  public const string Version="trader-worldgen-v1";public const int MaximumPrefabs=32,MaximumDescriptors=MaximumPrefabs*4;
  public readonly TraderDensity Density;public readonly bool Starter,Quests;public readonly TraderPrefab[] Prefabs;private readonly VanillaPrefabDescriptor[] descriptors;
  public TraderSettings(TraderDensity density,bool starter,bool quests,IEnumerable<string> records)
  {
   var lines=records.Select(r=>r.Trim()).Where(r=>r!="").OrderBy(r=>r,StringComparer.Ordinal).ToArray();if(lines.Length==0)throw new ArgumentException("The game files contain no usable trader. A world with traders cannot be created.");if(lines.Length>MaximumPrefabs)throw new ArgumentException("Too many trader prefabs");
   Density=density;Starter=starter;Quests=quests;Prefabs=lines.Select((l,i)=>new TraderPrefab(l,VanillaPrefabCatalog.Entries.Length+i*4)).ToArray();if(Prefabs.Select(p=>p.Name).Distinct(StringComparer.Ordinal).Count()!=Prefabs.Length)throw new ArgumentException("Trader prefab listed twice");
   descriptors=Prefabs.SelectMany(p=>p.Rotations).ToArray();
  }
  /// <summary>Percentage of the 4096 block cells that try to place a trader.</summary>
  public int Share{get{return Density==TraderDensity.Few?35:Density==TraderDensity.Normal?65:100;}}
  public string Options{get{return Density.ToString().ToLowerInvariant()+";starter="+(Starter?1:0)+";quests="+(Quests?1:0);}}
  public string Canonical{get{var b=new StringBuilder("traders="+Version+"\ntraderOptions="+Options+"\n");foreach(var p in Prefabs)b.Append("trader=").Append(p.Canonical).Append('\n');return b.ToString();}}
  public static TraderSettings Parse(string options,IEnumerable<string> records)
  {
   var m=Regex.Match(options??"","^(few|normal|many);starter=([01]);quests=([01])$",RegexOptions.CultureInvariant);if(!m.Success)throw new ArgumentException("Trader options: few|normal|many;starter=0|1;quests=0|1");
   return new TraderSettings((TraderDensity)Enum.Parse(typeof(TraderDensity),m.Groups[1].Value,true),m.Groups[2].Value=="1",m.Groups[3].Value=="1",records);
  }
  /// <summary>Null for a world without traders. An unknown version is refused, never ignored.</summary>
  public static TraderSettings FromProfile(string profile)
  {
   string version=null,options=null;var records=new List<string>();foreach(string line in profile.Split('\n')){if(line.StartsWith("traders=",StringComparison.Ordinal))version=line.Substring(8);else if(line.StartsWith("traderOptions=",StringComparison.Ordinal))options=line.Substring(14);else if(line.StartsWith("trader=",StringComparison.Ordinal))records.Add(line.Substring(7));}
   if(version==null){if(options!=null||records.Count>0)throw new ArgumentException("Trader settings without a version");return null;}if(version!=Version)throw new ArgumentException("Unknown trader version "+version);return Parse(options,records);
  }
  /// <summary>Content of the file written by tools/trader_catalogue.py.</summary>
  public static string[] ReadCatalogue(string text)
  {
   var lines=text.Replace("\r","").Split('\n').Where(l=>l!=""&&!l.StartsWith("#",StringComparison.Ordinal)).ToArray();if(lines.Length==0||lines[0]!="IWE-TRADER-CATALOGUE-1")throw new ArgumentException("No trader catalogue");return lines.Skip(1).ToArray();
  }
  public VanillaPrefabDescriptor Descriptor(int index){int i=index-VanillaPrefabCatalog.Entries.Length;return i>=0&&i<descriptors.Length?descriptors[i]:null;}
  public VanillaPrefabDescriptor Find(string name,int rotation){return descriptors.FirstOrDefault(d=>d.Name==name&&d.Rotation==rotation);}
  /// <summary>Descriptor of a stored number, for generated buildings and traders alike.</summary>
  public static VanillaPrefabDescriptor Resolve(int index,RegionalWorldSettings settings){return index<VanillaPrefabCatalog.Entries.Length?VanillaPrefabCatalog.Entries[index]:settings==null||settings.Traders==null?null:settings.Traders.Descriptor(index);}
 }
}

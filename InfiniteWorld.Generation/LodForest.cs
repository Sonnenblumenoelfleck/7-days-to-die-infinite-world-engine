using System;
using System.Collections.Generic;
using System.Threading;
using InfiniteWorld.Core;
namespace InfiniteWorld.Generation
{
 public enum LodCrown:byte{Conifer,Broadleaf,Column,Bare}
 /// <summary>Distant shape of one tree model. Sizes come from the block name until the client measured the real model.</summary>
 public sealed class LodSpecies
 {
  public readonly string BlockName;public readonly LodCrown Crown;public readonly AdvancedBiome Biome;public readonly float DefaultHeight,DefaultWidth;private volatile float[] measured;
  private LodSpecies(string name,AdvancedBiome biome)
  {
   BlockName=name;Biome=biome;bool broad=name.Contains("Oak")||name.Contains("Maple")||name.Contains("Azalea"),dead=name.Contains("Dead")||name.Contains("Dry")||name.Contains("Burnt")||name.Contains("Stump");Crown=name.Contains("Cactus")?LodCrown.Column:dead?LodCrown.Bare:broad?LodCrown.Broadleaf:LodCrown.Conifer;
   float height=name.Contains("Lrg")?21:name.Contains("Sml")?8:name.Contains("Cactus")?6:14;if(name.EndsWith("m",StringComparison.Ordinal)){int i=name.Length-1;while(i>0&&char.IsDigit(name[i-1]))i--;int metres;if(int.TryParse(name.Substring(i,name.Length-1-i),System.Globalization.NumberStyles.None,System.Globalization.CultureInfo.InvariantCulture,out metres))height=metres;}
   DefaultHeight=height;DefaultWidth=Crown==LodCrown.Conifer?Math.Max(4,height*.30f):Crown==LodCrown.Broadleaf?height*.80f:Crown==LodCrown.Column?1.6f:Math.Max(2,height*.18f);
  }
  public float Height{get{var m=measured;return m==null?DefaultHeight:m[0];}}public float Width{get{var m=measured;return m==null?DefaultWidth:m[1];}}
  /// <summary>Real model bounds. Returns true if the distant shape changes visibly.</summary>
  public bool Measure(float height,float width){if(!(height>=.5f&&height<=90&&width>=.3f&&width<=60))return false;bool changed=Math.Abs(height-Height)>Height*.08f||Math.Abs(width-Width)>Width*.15f;if(changed)measured=new[]{height,width};return changed;}
  /// <summary>Order is part of the cached tile format.</summary>
  public static readonly LodSpecies[] All;private static readonly Dictionary<string,int> index=new Dictionary<string,int>(StringComparer.Ordinal);
  static LodSpecies(){var list=new List<LodSpecies>();foreach(var v in VanillaVegetationCatalog.Entries)if(v.Category=="Tree"&&!index.ContainsKey(v.BlockName)){index.Add(v.BlockName,list.Count);list.Add(new LodSpecies(v.BlockName,v.Biome));}foreach(string name in new[]{"treeCactus01","treeCactus02","treeMountainPine12m","treeMountainPine19m","treeWinterPine13m","treeWinterPine19m","treeBurntMaple01","treeBurntMaple02"})if(!index.ContainsKey(name)){index.Add(name,list.Count);list.Add(new LodSpecies(name,name.Contains("Winter")?AdvancedBiome.Snow:name.Contains("Burnt")?AdvancedBiome.Burnt:name.Contains("Cactus")?AdvancedBiome.Desert:AdvancedBiome.Forest));}if(list.Count>255)throw new InvalidOperationException("LOD species budget");All=list.ToArray();}
  public static int Find(string blockName){int i;if(blockName.StartsWith("IWE_",StringComparison.Ordinal))blockName=blockName.Substring(4);return index.TryGetValue(blockName,out i)?i:-1;}
 }
 /// <summary>
 /// Trees of one tile at their planned positions. Coarser tiles hold a fixed,
 /// nested share of the same trees (1/4 per step, chosen by position); each drawn
 /// crown then stands for that many trees and covers their area. Forest edges,
 /// clearings and density therefore stay where they are at every distance.
 /// </summary>
 public sealed class LodForest
 {
  public static readonly LodForest Empty=new LodForest(0,new ushort[0],new ushort[0],new byte[0]);
  /// <summary>Every tree stands for 4^Share trees.</summary>
  public readonly int Share;public readonly ushort[] X,Z;public readonly byte[] Species;
  public LodForest(int share,ushort[] x,ushort[] z,byte[] species){if(share<0||share>7||x==null||z==null||species==null||x.Length!=z.Length||x.Length!=species.Length)throw new ArgumentException("LOD forest payload");foreach(byte s in species)if(s>=LodSpecies.All.Length)throw new ArgumentException("LOD forest species");Share=share;X=x;Z=z;Species=species;}
  public int Count{get{return X.Length;}}public long Bytes{get{return Count*5L;}}
  /// <summary>First level that thins trees; detail 0..3.</summary>
  public static int ShareFor(int level,int detail){return Math.Max(0,Math.Min(7,level-(detail>=3?4:detail==2?3:detail==1?3:2)));}
  public static LodForest Collect(AdvancedWorldGenerator world,ProceduralTile key,bool complete,int detail,CancellationToken token)
  {
   if(!world.Features)return Empty;int share=ShareFor(key.Level,detail);var x=new List<ushort>();var z=new List<ushort>();var species=new List<byte>();new IweDecorationPlanner(world).Canopy(key.OriginX,key.OriginZ,key.Size,share,complete,token,(px,pz,block)=>{int kind=LodSpecies.Find(block);if(kind<0)return;x.Add((ushort)(px-key.OriginX));z.Add((ushort)(pz-key.OriginZ));species.Add((byte)kind);});
   return x.Count==0?new LodForest(share,Empty.X,Empty.Z,Empty.Species):new LodForest(share,x.ToArray(),z.ToArray(),species.ToArray());
  }
 }
}

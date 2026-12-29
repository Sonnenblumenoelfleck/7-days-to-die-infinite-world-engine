using System;using System.Collections;using System.Collections.Generic;using System.Diagnostics;using System.IO;using System.Linq;using System.Threading;using InfiniteWorld.Core;using InfiniteWorld.Generation;using InfiniteWorld.Terrain.Experiment;
public sealed partial class NativeServerProbe
{
 /// <summary>
 /// The parts of the distant view and of the map that need the real blocks of the game but no graphics card: colours of all buildings, and
 /// the map colour of unpaved roads. building-masses.bin in the test folder is for tools/headless-lod.sh --masses and never leaves this computer. Nothing here is a picture of the game.
 /// </summary>
 private IEnumerator Visual()
 {
  var seen=new HashSet<string>();int count=0,blue=0,wrong=0;long bytes=0;double worst=0,sum=0;var names=new List<string>();var writer=new BinaryWriter(File.Create(Path.Combine(root,"building-masses.bin")));var kinds=new HashSet<ushort>();
  foreach(var d in VanillaPrefabCatalog.Entries)
  {
   if(!seen.Add(d.Name+":"+d.Rotation))continue;var t=Stopwatch.StartNew();var m=BuildingTones.Read(d.Name,d.Rotation);if(m==null){wrong++;continue;}
   double ms=t.Elapsed.TotalMilliseconds;worst=Math.Max(worst,ms);sum+=ms;count++;bytes+=m.Bytes;var saved=m.Save();writer.Write(d.Name+":"+d.Rotation);writer.Write(saved.Length);writer.Write(saved);
   // Mean colour of the walls. Blue means that blue clearly leads; hardly any building of the game is like that.
   double r=0,g=0,b=0;int n=0;for(int z=0;z<m.Depth;z++)for(int x=0;x<m.Width;x++)for(int side=0;side<4;side++)for(int y=0;y<m.Height(x,z);y++){ushort tone;if(!m.Wall(x,y,z,side,out tone)||tone==LodTone.Open)continue;int a,c,e;LodTone.Unpack(tone,out a,out c,out e);r+=a;g+=c;b+=e;n++;kinds.Add(tone);}
   if(n>0&&b/n>r/n+18&&b/n>g/n+6){blue++;if(names.Count<12)names.Add(d.Name+"="+(int)(r/n)+"/"+(int)(g/n)+"/"+(int)(b/n));}if(count%8==0)yield return .001;
  }
  writer.Dispose();data["buildings"]=count;data["notLoaded"]=wrong;data["wallTones"]=kinds.Count;data["blueBuildings"]=blue;data["blueNames"]=string.Join(" ",names.ToArray());data["avgLoadAndReadMs"]=Math.Round(sum/Math.Max(1,count),2);data["maxLoadAndReadMs"]=Math.Round(worst,1);data["massMB"]=Math.Round(bytes/1048576.0,1);
  Require(count>100&&kinds.Count>50,"buildings have no colours of their own: "+count+" buildings, "+kinds.Count+" tones");
  // An unpaved road in the generated world: its blocks stay as they are, its map colour is the one of the gravel roads of the game.
  long rx=0,rz=0;bool found=false;Func<long,long,bool> unpaved=(x,z)=>{if(Source.Column(x,z).Surface!=GroundMaterial.Dirt||Source.Hydrology.Sample(x,z).Wet)return false;rx=x;rz=z;return found=true;};
  // Access ways of single buildings outside of towns are the most common ones, then whole tracks.
  var search=System.Threading.Tasks.Task.Run(()=>{for(int ring=0;ring<10&&!found;ring++)for(int cz=-ring;cz<=ring&&!found;cz++)for(int cx=-ring;cx<=ring&&!found;cx++){if(Math.Max(Math.Abs(cx),Math.Abs(cz))!=ring)continue;
   foreach(var p in Source.RuralPois.Nearby(cx*1024L,cz*1024L)){if(found||!p.HasAccess)continue;for(int k=2;k<8&&!found;k++)unpaved((p.EntranceX*k+p.JunctionX*(10-k))/10,(p.EntranceZ*k+p.JunctionZ*(10-k))/10);}
   foreach(var road in Source.RegionalRoads.Touching(cx*1024L,cz*1024L,cx*1024L+1023,cz*1024L+1023))if(road.Class==RoadClass.Track)for(int k=road.X.Length/2;k<road.X.Length&&!found;k+=3)unpaved((long)road.X[k],(long)road.Z[k]);}});
  while(!search.IsCompleted)yield return .05;search.Wait();Require(found,"no unpaved road near the start");yield return Go(rx,rz,2);
  int roads=0,exact=0,other=0,changed=0;double mapMs=0;int chunks=0;var gravel=Block.GetBlockValue("terrGravel",false);var dirt=Block.GetBlockValue("terrDirt",false);string example="";var kindsOff=new List<string>();int quirks=0;
  for(int dz=-1;dz<=1;dz++)for(int dx=-1;dx<=1;dx++)
  {
   var c=ChunkOf(rx+dx*16,rz+dz*16);if(c==null)continue;c.bMapDirty=true;var t=Stopwatch.StartNew();var colours=c.GetMapColors();mapMs+=t.Elapsed.TotalMilliseconds;chunks++;
   for(int z=0;z<16;z++)for(int x=0;x<16;x++)
   {
    int y=c.GetHeight(x,z);var block=c.GetBlock(x,y,z);while(y>0&&(block.isair||block.Block.IsTerrainDecoration)){y--;block=c.GetBlock(x,y,z);}if(c.GetWater(x,y,z).HasMass()||c.GetWater(x,Math.Min(255,y+1),z).HasMass())continue;var normal=c.GetTerrainNormal(x,z);
    ushort own=Utils.ToColor5(block.Block.GetMapColor(block,normal,y)),shown=colours[x+z*16];bool bed=block.type==dirt.type&&c.GetBlock(x,y-2,z).type==gravel.type;
    if(bed){roads++;if(shown==Utils.ToColor5(gravel.Block.GetMapColor(gravel,normal,y)))exact++;if(example==""){byte r,g,b,r2,g2,b2;MapColor.Decode(own,out r,out g,out b);MapColor.Decode(shown,out r2,out g2,out b2);example=r+"/"+g+"/"+b+" -> "+r2+"/"+g2+"/"+b2;}}
    else{other++;/* The game keeps reading the layer it began in when the ground lies in the next one, so a few of its own colours differ. */if(shown!=own)quirks++;if(shown!=own&&shown==Utils.ToColor5(gravel.Block.GetMapColor(gravel,normal,y))){changed++;if(kindsOff.Count<6)kindsOff.Add(block.Block.GetBlockName()+" own="+own+" shown="+shown+" below="+c.GetBlock(x,y-1,z).Block.GetBlockName()+"/"+c.GetBlock(x,y-2,z).Block.GetBlockName()+" y="+y+" water="+c.GetWater(x,y,z).GetMass());}}
   }
  }
  data["roadAt"]=rx+","+rz;data["roadColumns"]=roads;data["roadColour"]=example;data["otherColumns"]=other;data["gameOwnDeviations"]=quirks;data["different"]=string.Join("; ",kindsOff.ToArray());data["mapColourMsPerChunk"]=Math.Round(mapMs/Math.Max(1,chunks),3);
  Require(roads>20&&exact==roads,"map colour of unpaved roads: "+exact+" of "+roads);Require(changed==0,"map colour of other ground changed: "+changed);
 }
}

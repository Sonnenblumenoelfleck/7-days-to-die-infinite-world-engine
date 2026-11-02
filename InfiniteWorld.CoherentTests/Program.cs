using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading.Tasks;
using System.IO;
using InfiniteWorld.Core;
using InfiniteWorld.Generation;
using InfiniteWorld.Protocol;
class Program
{
 static int count;static void A(bool value,string label){count++;if(!value)throw new Exception(label);}static void Bad(Action action,string label){bool bad=false;try{action();}catch{bad=true;}A(bad,label);}
 static void Main()
 {
  var p=new CoherentProfile(414141);var source=new CoherentTerrainProvider(p);A(CoherentProfile.Parse(p.Canonical).Fingerprint==p.Fingerprint,"profile restart identity");var culture=CultureInfo.CurrentCulture;CultureInfo.CurrentCulture=new CultureInfo("ar-SA");A(new CoherentProfile(414141).Fingerprint==p.Fingerprint,"culture independent identity");CultureInfo.CurrentCulture=culture;
  Bad(()=>CoherentProfile.Parse(p.Canonical+"seed=2\n"),"duplicate config");Bad(()=>new CoherentProfile(1,maxX:4096),"outer native admission closed");Bad(()=>new CoherentProfile(1,cacheTiles:65),"bounded cache config");Bad(()=>new CoherentProfile(1,shape:"unknown"),"unknown algorithm shape");
  var biomes=new HashSet<ClimateBiome>();var forms=new HashSet<LandscapeKind>();float min=255,max=0;
  for(int z=0;z<=2048;z+=16)for(int x=0;x<=2048;x+=16){var s=source.Sample(x,z);A(s.Height>=32&&s.Height<=224,"vertical limits");A(s.Height==new CoherentTerrainProvider(p).Sample(x,z).Height,"repeat/restart sample");biomes.Add(s.Biome);forms.Add(s.Landscape);min=Math.Min(min,s.Height);max=Math.Max(max,s.Height);if(x<2048)A(Math.Abs(s.Height-source.Sample(x+1,z).Height)<4,"bounded local slope");}
  A(biomes.Count==4,"four climate biomes inside test area");A(forms.Count>=4,"multiple landscape forms");A(max-min>35,"terrain variation");
  foreach(long x in new[]{long.MinValue,long.MaxValue,-9007199254741999L,-513L,-512L,-1L,0L,511L,512L,9007199254741999L}){var a=source.Sample(x,x);A(a.Height==new CoherentTerrainProvider(p).Sample(x,x).Height,"Int64 relative noise reproducibility");}
  var cache=new LodTileCache(source,512,257,256,2);int fallback=0;Func<float[,]> original=()=>{fallback++;return new float[257,257];};var left=cache.Get(0,0,original);var right=cache.Get(1,0,original);
  for(int z=0;z<=256;z++){A(left[z,256]==right[z,0],"shared native LOD edge");for(int x=0;x<=256;x+=16)A(left[z,x]*256==source.Sample(x*2,z*2).Height,"LOD and native height source equal");}
  A(fallback==0,"no vanilla heights in interior");A(object.ReferenceEquals(left,cache.Get(0,0,original)),"unchanged tile reused");cache.Get(2,0,original);A(cache.Count==2&&cache.Evictions==1,"LRU bounded");cache.Get(-1,0,original);A(fallback==1,"outside vanilla fallback");
  Parallel.For(0,64,i=>{var a=cache.Get(i%4,0,original);if(a[0,0]*256!=source.Sample(i%4*512,0).Height)throw new Exception("concurrent tile mismatch");});A(cache.Count<=2,"parallel cache budget");cache.Clear();A(cache.Count==0,"LOD cleanup releases data");
  var partialSource=new CoherentTerrainProvider(new CoherentProfile(414141,minX:512,minZ:512,maxX:1536,maxZ:1536));var partial=new LodTileCache(partialSource,1024,257,256,1);var baseline=new float[257,257];baseline[0,0]=.2f;var mixed=partial.Get(0,0,()=>baseline);A(mixed[0,0]==.2f&&baseline[256,256]==0,"partial tile preserves original without modifying it");A(mixed[256,256]*256==partialSource.Sample(1024,1024).Height,"partial tile IWE portion");
  A(CoherentTerrainProvider.Density(64,63,true)==-128,"deep solid density");A(CoherentTerrainProvider.Density(64,64,true)==-64,"native fractional density solid");A(CoherentTerrainProvider.Density(64,65,false)==63,"native fractional density air");A(CoherentTerrainProvider.Density(64,66,false)==127,"deep air density");
  var registry=new GeneratorIdentityRegistry();registry.Register("world","coherent-v2:"+p.Fingerprint);A(registry.Resolve("world","fixture-v1")=="coherent-v2:"+p.Fingerprint,"shared profile over existing handshake");A(registry.Resolve("vanilla","fixture-v1")=="fixture-v1","vanilla identity unchanged");Bad(()=>registry.Register("world","different"),"conflicting metadata rejected");for(int i=1;i<16;i++)registry.Register("world"+i,"v1");Bad(()=>registry.Register("overflow","v1"),"metadata registry budget");
  var identity=new CompatibilityIdentity("3.4.0","0.1.0",1,"coherent-v2:"+p.Fingerprint,"IWE_CoherentLab/IWE_CoherentLab");using(var ms=new MemoryStream()){HandshakeCodec.Write(new BinaryWriter(ms),identity,false);ms.Position=0;bool response;var peer=HandshakeCodec.Read(new BinaryReader(ms),out response);identity.RequireCompatible(peer);A(!response,"existing wire frame carries exact profile identity");Bad(()=>identity.RequireCompatible(new CompatibilityIdentity("3.4.0","0.1.0",1,"coherent-v2:"+new CoherentProfile(414142).Fingerprint,identity.WorldId)),"different server/client seed rejected");}
  var plan=source.CreatePlanGenerator(new WorldConfiguration("coherent-plan",p.Seed,regionSize:32));A(plan.GenerateAsync(new RegionCoordinate(0,0),p.Seed).Result.GeneratorVersion.Contains(p.Fingerprint),"scheduler plan identity uses central profile");Bad(()=>source.CreatePlanGenerator(new WorldConfiguration("wrong",p.Seed+1)),"plan cannot silently use another seed");
  var outerProfile=new CoherentProfile(414141,minX:-2048,minZ:-2048,maxX:2048,maxZ:2048);var outerSource=new CoherentTerrainProvider(outerProfile);var window=new WorldExpansionWindow(outerProfile,WorldExpansionWindow.Canonical);
  Bad(()=>new WorldExpansionWindow(p,WorldExpansionWindow.Canonical),"expansion rejects legacy bounds");Bad(()=>new WorldExpansionWindow(outerProfile,WorldExpansionWindow.Canonical+" "),"unreviewed expansion config");
  A(window.Contains(2048,0)&&window.Contains(-2049,0)&&window.Contains(0,2048)&&window.Contains(0,-2049),"all outer directions addressable");A(!window.Contains(long.MaxValue,0)&&!window.Contains(0,long.MinValue)&&!window.Contains(3072,0),"sampling envelope exact and bounded");
  string expansionWire="coherent-v2:"+outerProfile.Fingerprint+":"+WorldExpansionWindow.Identity+"~iwe:"+BuildIdentity.Id;var expansionPeer=new CompatibilityIdentity("3.4.0 b10","0.1.0",1,expansionWire,"world");
  using(var wire=new MemoryStream()){HandshakeCodec.Write(new BinaryWriter(wire),expansionPeer,false);wire.Position=0;bool reply;var restoredPeer=HandshakeCodec.Read(new BinaryReader(wire),out reply);expansionPeer.RequireCompatible(restoredPeer);A(!reply,"expansion identity including build fits actual wire budget");Bad(()=>expansionPeer.RequireCompatible(new CompatibilityIdentity("3.4.0 b10","0.1.0",1,"coherent-v2:"+outerProfile.Fingerprint+"~iwe:"+BuildIdentity.Id,"world")),"disabled peer cannot join expansion world");}
  A(!window.IntersectsTile(long.MaxValue,0,512)&&!window.ContainsTile(long.MinValue,0,512),"tile arithmetic cannot overflow");
  var outerCache=new LodTileCache(outerSource,512,257,256,2,window);Func<float[,]> forbidden=()=>{throw new Exception("unexpected vanilla fallback in expansion");};
  foreach(int tx in new[]{4,-5,0}){int tz=tx==0?4:0;var tile=outerCache.Get(tx,tz,forbidden);for(int z=0;z<=256;z+=16)for(int x=0;x<=256;x+=16)A(tile[z,x]*256==outerSource.Sample(tx*512+x*2,tz*512+z*2).Height,"outside native and LOD common source");}
  var innerEdge=outerCache.Get(3,0,forbidden);var outerEdge=outerCache.Get(4,0,forbidden);for(int z=0;z<=256;z++)A(innerEdge[z,256]==outerEdge[z,0],"bootstrap expansion seamless edge");
  Parallel.For(0,24,i=>outerCache.Get(i%2==0?4:-5,0,forbidden));A(outerCache.Count<=2,"outer concurrent cache bounded");
  A(new CoherentTerrainProvider(CoherentProfile.Parse(outerProfile.Canonical)).Sample(2049,1).Height==outerSource.Sample(2049,1).Height,"outside restart deterministic");
  Console.WriteLine("PASS coherent terrain/biomes/LOD/cache/identity: "+count+" assertions; biomes="+biomes.Count+" landscapeForms="+forms.Count+" heightRange="+min.ToString("F2",CultureInfo.InvariantCulture)+".."+max.ToString("F2",CultureInfo.InvariantCulture)+" (pure data; no GPU proof)");
 }
}

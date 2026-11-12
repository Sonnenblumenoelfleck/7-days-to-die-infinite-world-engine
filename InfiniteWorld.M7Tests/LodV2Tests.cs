using System;
using System.Linq;
using System.Threading;
using InfiniteWorld.Generation;

static class LodV2Tests
{
 static int checks;
 static void Check(bool value,string message){checks++;if(!value)throw new Exception(message);}
 public static int Run()
 {
  var source=new CoherentTerrainProvider(new CoherentProfile(414141));var advanced=new AdvancedWorldGenerator(source);
  string fingerprint=AdvancedWorldProfile.Fingerprint(source.Profile);
  foreach(string name in new[]{"Performance","Balanced","Quality","Ultra"}){
   var quality=LodQualitySettings.Parse(name);
   int[] sizes=Enumerable.Range(0,8).Select(level=>quality.BaseResolution(new ProceduralTile(0,0,level))).ToArray();
   Check(sizes.All(n=>n==16||n==32||n==64||n==128),"bounded power-of-two resolution");
   Check(sizes[0]>16&&Enumerable.Range(0,8).Select(level=>(128<<level)/sizes[level]).Distinct().Count()==8,"near/far geometric spacing tiers");
   Check(AdvancedWorldProfile.Fingerprint(source.Profile)==fingerprint,"client quality preserves world fingerprint");
  }
  Check(LodQualitySettings.ProjectedError(2,100,1080,60)>LodQualitySettings.ProjectedError(2,1000,1080,60),"screen error decreases with distance");
  Check(LodQualitySettings.ProjectedError(2,100,2160,60)==2*LodQualitySettings.ProjectedError(2,100,1080,60),"screen resolution affects error");
  var tile=new ProceduralTile(-1,2,0);
  foreach(int n in new[]{16,32,64,128}){
   var a=new ProceduralLodData(source,tile,CancellationToken.None,null,null,n,(x,z)=>(byte)advanced.Column(x,z).Surface);
   var b=new ProceduralLodData(source,new ProceduralTile(0,2,0),CancellationToken.None,null,null,32);
   Check(a.Heights.Length==(n+1)*(n+1)&&a.SurfaceMaterials.Length==n*n,"actual variable geometry/material arrays");
   for(int z=0;z<=Math.Min(n,32);z++){int az=z*n/Math.Min(n,32),bz=z*32/Math.Min(n,32);Check(a.Heights[az*(n+1)+n]==b.Heights[bz*33],"mixed-resolution shared boundary vertices");}
   for(int z=0;z<n;z+=Math.Max(1,n/8))for(int x=0;x<n;x+=Math.Max(1,n/8)){
    long gx=tile.OriginX+x*tile.Size/n+tile.Size/n/2,gz=tile.OriginZ+z*tile.Size/n+tile.Size/n/2;
    Check(a.SurfaceMaterials[z*n+x]==(byte)advanced.Column(gx,gz).Surface,"LOD samples actual surface class rather than biome enum");
   }
  }
  Func<long,long,float?> rough=(x,z)=>x%8==2?10f:0f;
  var performance=LodQualitySettings.Parse("Performance");var roughTile=new ProceduralTile(0,0,0);
  var near=AdaptiveLodBuilder.Build(source,roughTile,CancellationToken.None,performance,0,0,1080,60,rough);
  var far=AdaptiveLodBuilder.Build(source,roughTile,CancellationToken.None,performance,100000,100000,1080,60,rough);
  var changedMaterial=AdaptiveLodBuilder.Build(source,roughTile,CancellationToken.None,performance,100000,100000,1080,60,(x,z)=>5f,advanced,true,(x,z)=>(byte)GroundMaterial.Asphalt);Check(changedMaterial.SurfaceMaterials.All(m=>m==(byte)GroundMaterial.Asphalt),"authoritative surface block overrides procedural biome material");
  var flat=AdaptiveLodBuilder.Build(source,roughTile,CancellationToken.None,performance,0,0,1080,60,(x,z)=>5f);
  var roadBoundary=AdaptiveLodBuilder.Build(source,roughTile,CancellationToken.None,performance,100000,100000,1080,60,(x,z)=>5f,advanced,true,(x,z)=>(byte)(x==0?GroundMaterial.Asphalt:GroundMaterial.Snow));
  Check(roadBoundary.Resolution==performance.MaxCells,"flat distant material boundary refines independently of screen-space height error");
  var mixed=new ProceduralLodData(source,new ProceduralTile(-1,-1,0),CancellationToken.None,null,null,128,(x,z)=>(byte)(x==-128?GroundMaterial.Asphalt:GroundMaterial.Snow));
  Check(mixed.SurfaceMaterials.Count(m=>m==(byte)GroundMaterial.Asphalt)==128,"one-block negative-coordinate road retains spatial column at block resolution");
  AdaptiveLodBuilder.BuildMaterialMap(mixed,(x,z)=>(byte)(x==-128?GroundMaterial.Asphalt:GroundMaterial.Snow),512,CancellationToken.None);
  Check(mixed.MaterialResolution==128&&mixed.DetailMaterials.Count(m=>m==(byte)GroundMaterial.Asphalt)==128,"material map preserves block-width road at negative coordinates");
  var distantSurface=new ProceduralLodData(source,new ProceduralTile(-1,-1,5),CancellationToken.None);
  AdaptiveLodBuilder.BuildMaterialMap(distantSurface,(x,z)=>(byte)(Math.Abs(z+2048)<=6?GroundMaterial.Asphalt:GroundMaterial.Snow),512,CancellationToken.None);
  Check(distantSurface.Resolution==16&&distantSurface.MaterialResolution==512,"far material resolution is independent of geometry");
  for(int x=0;x<512;x++)Check(distantSurface.DetailMaterials[255*512+x]==(byte)GroundMaterial.Asphalt&&distantSurface.DetailMaterials[256*512+x]==(byte)GroundMaterial.Asphalt,"four-kilometre road remains continuous within coarse tile");
  Check(near.Resolution>far.Resolution&&near.Resolution>flat.Resolution,"screen error/terrain variation controls refinement");
  foreach(int radius in new[]{2048,4096,8192,16384}){
   var plan=ProceduralLodPlanner.Plan(-15000,3000,radius);
   Check(plan.Length<=256&&plan.Select(t=>t.Level).Distinct().Count()>1,"moving multi-level distance plan within budget");
   // Sample coverage independently from the quadtree traversal.
   for(int z=-radius;z<=radius;z+=Math.Max(1,radius/8))for(int x=-radius;x<=radius;x+=Math.Max(1,radius/8)){
    if((long)x*x+(long)z*z>(long)radius*radius)continue;
    long gx=-15000+x,gz=3000+z;
    Check(plan.Count(t=>gx>=t.OriginX&&gx<t.OriginX+t.Size&&gz>=t.OriginZ&&gz<t.OriginZ+t.Size)==1,"single complete leaf coverage");
   }
  }
  Check(fingerprint==AdvancedWorldProfile.Fingerprint(source.Profile),"render construction leaves generation identity intact");
  Console.WriteLine("PASS LOD V2: "+checks+" checks; graphicsTested=false nativeChunksGenerated=0");return checks;
 }
}

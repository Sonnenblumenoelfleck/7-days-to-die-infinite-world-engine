using System;
using System.Collections.Generic;
using System.Threading;
using InfiniteWorld.Core;
namespace InfiniteWorld.Generation
{
 /// <summary>Direction to the sun, a unit vector, and how strong its shadows are: 0 at night. Never changed after creation.</summary>
 public sealed class LodSun
 {
  public readonly double X,Y,Z,Strength;public LodSun(double x,double y,double z,double strength){double l=Math.Sqrt(x*x+y*y+z*z);if(!(l>1e-6)){X=0;Y=1;Z=0;Strength=0;return;}X=x/l;Y=y/l;Z=z/l;Strength=Y<.035?0:Math.Max(0,Math.Min(1,strength))*Math.Min(1,(Y-.035)/.1);}
  /// <summary>True when shadows for the other sun look the same.</summary>
  public bool Near(LodSun other){return other!=null&&(Strength==0&&other.Strength==0||Math.Abs(Strength-other.Strength)<.12&&X*other.X+Y*other.Y+Z*other.Z>.9985);}
 }
 /// <summary>
 /// Shadows on the distant ground, computed on workers from the same data the ground, trees and buildings are drawn from:
 /// hills and hollows, tree crowns and buildings, for the present position of the sun. One value per point of the
 /// ground texture map, 255 in full light. Native chunks keep the shadows of the game; nothing is shaded twice.
 /// </summary>
 public sealed class LodShade
 {
  private const double TreeReach=56,BuildingReach=110;
  private readonly Dictionary<ProceduralTile,LodTile> tiles=new Dictionary<ProceduralTile,LodTile>();private readonly Func<int,LodMass> mass;private readonly Func<ChunkCoordinate,bool> edited;public readonly LodSun Sun;public readonly bool Objects;private float highest;
  /// <summary>scene: tiles on screen, never changed any more. edited: chunks whose generated trees and buildings no longer hold.</summary>
  public LodShade(LodSun sun,bool objects,IEnumerable<LodTile> scene,Func<int,LodMass> mass=null,Func<ChunkCoordinate,bool> edited=null)
  {
   Sun=sun;Objects=objects;this.mass=mass;this.edited=edited;if(scene!=null)foreach(var t in scene)if(t!=null)tiles[t.Key]=t;highest=-1;
  }
  private float Highest(){if(highest>=0)return highest;float top=0;foreach(var t in tiles.Values)for(int i=0;i<t.Heights.Length;i+=3)top=Math.Max(top,t.Heights[i]);return highest=top+4;}
  // Ground of the tile itself, or of whatever is on screen beside it. Without either the view is free.
  private float Ground(LodTile own,double x,double z)
  {
   int size=own.Key.Size;if(x>=0&&z>=0&&x<=size&&z<=size)return LodTile.Height(own.Heights,own.Cells,own.Step,x,z);long gx=own.Key.OriginX+(long)Math.Floor(x),gz=own.Key.OriginZ+(long)Math.Floor(z);
   for(int level=0;level<8;level++){LodTile t;if(tiles.TryGetValue(new ProceduralTile(CoordinateConverter.FloorDivide(gx,128<<level),CoordinateConverter.FloorDivide(gz,128<<level),level),out t))return LodTile.Height(t.Heights,t.Cells,t.Step,x+(own.Key.OriginX-t.Key.OriginX),z+(own.Key.OriginZ-t.Key.OriginZ));}return -1;
  }
  /// <summary>(Cells+1)^2 values, or null if everything is lit alike.</summary>
  public byte[] Compute(LodTile tile,CancellationToken token)
  {
   int n=tile.Cells+1,step=tile.Step;var result=new byte[n*n];double flat=Math.Sqrt(Sun.X*Sun.X+Sun.Z*Sun.Z),dx=flat<1e-6?0:Sun.X/flat,dz=flat<1e-6?0:Sun.Z/flat,rise=flat<1e-6?1e6:Sun.Y/flat;bool sunny=Sun.Strength>0;float top=Math.Max(Highest(),0);for(int i=0;i<tile.Heights.Length;i++)top=Math.Max(top,tile.Heights[i]);
   var objects=sunny&&Objects?Cast(tile,dx,dz,rise,token):null;int ring=Math.Max(1,Math.Min(8/step,tile.Cells/4));bool any=false;
   for(int z=0;z<n;z++)
   {
    token.ThrowIfCancellationRequested();for(int x=0;x<n;x++)
    {
     float h=tile.At(x,z);double dark=0;
     if(sunny)for(double d=step;d<2600&&dark<1;d*=1.15){double line=h+d*rise;if(line>top)break;double over=Ground(tile,x*step+dx*d,z*step+dz*d)-line-.4;if(over>0)dark=Math.Max(dark,Math.Min(1,over/(.6+d*.04)));}
     if(objects!=null)dark=1-(1-dark)*(1-objects[z*n+x]);
     // Hollows see less of the sky, at every hour.
     // Same distance on both sides, also at the border of the tile, so that a slope is no hollow and neighbours agree.
     int rx=Math.Min(ring,Math.Min(x+1,n-x)),rz=Math.Min(ring,Math.Min(z+1,n-z));double bend=((tile.At(x-rx,z)+tile.At(x+rx,z))/2-h)/(rx*step)+((tile.At(x,z-rz)+tile.At(x,z+rz))/2-h)/(rz*step),hollow=Math.Max(0,Math.Min(.18,bend*.225));
     int v=(int)(255*(1-.5*Sun.Strength*dark)*(1-hollow)+.5);result[z*n+x]=(byte)Math.Max(60,Math.Min(255,v));any|=v<252;
    }
   }
   return any?result:null;
  }
  private float[] Cast(LodTile tile,double dx,double dz,double rise,CancellationToken token)
  {
   int n=tile.Cells+1,step=tile.Step,size=tile.Key.Size;var cover=new float[n*n];var sources=new List<LodTile>{tile};
   foreach(var t in tiles.Values){if(t.Key.Equals(tile.Key))continue;double gx=t.Key.OriginX-tile.Key.OriginX,gz=t.Key.OriginZ-tile.Key.OriginZ;if(gx<size+BuildingReach&&gz<size+BuildingReach&&gx+t.Key.Size>-BuildingReach&&gz+t.Key.Size>-BuildingReach&&!Overlaps(t.Key,tile.Key))sources.Add(t);}
   foreach(var from in sources)
   {
    token.ThrowIfCancellationRequested();double ox=from.Key.OriginX-tile.Key.OriginX,oz=from.Key.OriginZ-tile.Key.OriginZ;var forest=from.Forest;bool own=object.ReferenceEquals(from,tile);
    for(int i=0;i<forest.Count;i++)
    {
     double x=ox+forest.X[i],z=oz+forest.Z[i];if(!own&&(x<-TreeReach||z<-TreeReach||x>size+TreeReach||z>size+TreeReach)||Gone(from,forest.X[i],forest.Z[i]))continue;var kind=LodSpecies.All[forest.Species[i]];
     // The shadow of a crown is an ellipse that gets longer as the sun sinks, beside the trunk a little darkness stays.
     double across=kind.Width*.42,far=Math.Min(TreeReach-8,kind.Height*.55/rise),along=Math.Min(TreeReach/2,Math.Sqrt(across*across+Math.Pow(kind.Height*.32/rise,2)));Stamp(cover,n,step,x-dx*far,z-dz*far,dx,dz,along,across,.72f,1<<(2*forest.Share));if(step<=4&&forest.Share==0)Stamp(cover,n,step,x,z,dx,dz,across*.6,across*.6,.3f,1);
    }
    if(mass!=null)foreach(var site in from.Structures.Sites){var m=mass(site.Prefab);if(m!=null&&!Gone(from,site.X+m.Width/2,site.Z+m.Depth/2))Building(cover,tile,m,ox+site.X,oz+site.Z,site.Y,dx,dz,rise);}
   }
   return cover;
  }
  private static bool Overlaps(ProceduralTile a,ProceduralTile b){return a.OriginX<b.OriginX+b.Size&&b.OriginX<a.OriginX+a.Size&&a.OriginZ<b.OriginZ+b.Size&&b.OriginZ<a.OriginZ+a.Size;}
  private bool Gone(LodTile tile,int x,int z){return edited!=null&&edited(new ChunkCoordinate(CoordinateConverter.FloorDivide(tile.Key.OriginX+x,16),CoordinateConverter.FloorDivide(tile.Key.OriginZ+z,16)));}
  private static void Add(float[] cover,int i,float v){cover[i]=1-(1-cover[i])*(1-Math.Min(1,v));}
  private static void Stamp(float[] cover,int n,int step,double x,double z,double dx,double dz,double along,double across,float strength,int trees)
  {
   if(across<step*.75||trees>1)
   {
    // Smaller than a texel: only the covered share matters.
    double share=Math.Min(1,Math.PI*along*across*trees/((double)step*step))*strength,u=x/step,v=z/step;int ix=(int)Math.Floor(u),iz=(int)Math.Floor(v);double fx=u-ix,fz=v-iz;for(int k=0;k<4;k++){int px=ix+(k&1),pz=iz+(k>>1);if(px<0||pz<0||px>=n||pz>=n)continue;Add(cover,pz*n+px,(float)(share*((k&1)==0?1-fx:fx)*(k<2?1-fz:fz)));}return;
   }
   double reach=Math.Max(along,across);int x0=Math.Max(0,(int)Math.Ceiling((x-reach)/step)),x1=Math.Min(n-1,(int)Math.Floor((x+reach)/step)),z0=Math.Max(0,(int)Math.Ceiling((z-reach)/step)),z1=Math.Min(n-1,(int)Math.Floor((z+reach)/step));
   for(int j=z0;j<=z1;j++)for(int i=x0;i<=x1;i++){double px=i*step-x,pz=j*step-z,a=(px*dx+pz*dz)/along,b=(pz*dx-px*dz)/across,r=a*a+b*b;if(r<1)Add(cover,j*n+i,(float)(strength*Math.Min(1,(1-r)*2.2)));}
  }
  private static void Building(float[] cover,LodTile tile,LodMass mass,double x,double z,double y,double dx,double dz,double rise)
  {
   int n=tile.Cells+1,step=tile.Step;while(mass.Scale<Math.Min(8,Math.Max(2,step/2)))mass=mass.Half();int scale=mass.Scale,high=0;foreach(byte t in mass.Top)high=Math.Max(high,t);if(high==0)return;double width=mass.Width*scale,depth=mass.Depth*scale,size=tile.Key.Size;if(x>size+BuildingReach||z>size+BuildingReach||x+width<-BuildingReach||z+depth<-BuildingReach)return;
   double reach=Math.Min(BuildingReach,high*scale/rise+scale);int x0=Math.Max(0,(int)Math.Floor((x-Math.Max(0,dx)*reach)/step)),x1=Math.Min(n-1,(int)Math.Ceiling((x+width-Math.Min(0,dx)*reach)/step)),z0=Math.Max(0,(int)Math.Floor((z-Math.Max(0,dz)*reach)/step)),z1=Math.Min(n-1,(int)Math.Ceiling((z+depth-Math.Min(0,dz)*reach)/step));
   for(int j=z0;j<=z1;j++)for(int i=x0;i<=x1;i++)
   {
    double g=tile.At(i,j)+.6;for(double d=0;d<=reach;d+=scale)
    {
     int cx=(int)Math.Floor((i*step+dx*d-x)/scale),cz=(int)Math.Floor((j*step+dz*d-z)/scale);if(cx<0||cz<0||cx>=mass.Width||cz>=mass.Depth)continue;int t=mass.Top[cz*mass.Width+cx];if(t==0||y+t*scale<=g+d*rise)continue;Add(cover,j*n+i,.95f);break;
    }
   }
  }
  /// <summary>Texture weights with the shade in them: the ground shader multiplies the colour with their sum.</summary>
  public static byte[] Apply(byte[] pixels,byte[] shade){if(shade==null)return pixels;if(pixels.Length!=shade.Length*4)throw new ArgumentException("LOD shade size");var result=new byte[pixels.Length];for(int i=0;i<pixels.Length;i++)result[i]=(byte)((pixels[i]*shade[i>>2]+127)/255);return result;}
 }
}

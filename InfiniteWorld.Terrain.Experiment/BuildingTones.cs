using System;using InfiniteWorld.Generation;
namespace InfiniteWorld.Terrain.Experiment
{
 /// <summary>Colours of real blocks for the distant view, from the average colour the game stores with every block texture.</summary>
 public static class BuildingTones
 {
  private static readonly BlockFace[] faces={BlockFace.West,BlockFace.East,BlockFace.South,BlockFace.North,BlockFace.Top};
  /// <summary>One side of a block, rotation and paint included. Negative: nothing to draw.</summary>
  public static int Tone(BlockValue value,long paint,int side)
  {
   if(!StaticBlockSource.Renderable(value))return -1;var block=value.Block;int face=(int)faces[side],id=0;if(block.shape is BlockShapeNew){if(BlockShapeNew.convertRotationCached==null)throw new StaticLodPendingException();face=BlockShapeNew.convertRotationCached[value.rotation,face];}
   int mesh=block.MeshIndex;if(mesh==0&&BlockTextureData.list!=null){var data=BlockTextureData.list[Chunk.Value64FullToIndex(paint,(BlockFace)face)];if(data!=null)id=data.TextureID;}if(id==0)id=block.GetSideTextureId(value,(BlockFace)face,0);
   var meshes=MeshDescription.meshes;if(meshes!=null&&mesh<meshes.Length&&meshes[mesh].textureAtlas!=null){var map=meshes[mesh].textureAtlas.uvMapping;if(id>0&&id<map.Length&&map[id].blockW!=0)return Pack(map[id].color);}
   return block.bMapColorSet?Pack(block.MapColor):LodMass.Tone(LodMass.Classify(block.GetBlockName()));
  }
  private static int Pack(UnityEngine.Color c){return LodTone.Pack((int)(c.r*255+.5f),(int)(c.g*255+.5f),(int)(c.b*255+.5f));}
  /// <summary>By name, for tools. Null if the installed game has no such prefab.</summary>
  public static LodMass Read(string name,int rotation){Prefab prefab;try{prefab=NativePrefabs.Load(name,rotation);}catch(InvalidOperationException){return null;}return prefab==null?null:Read(prefab);}
  /// <summary>Outline of an installed prefab in its real colours.</summary>
  public static LodMass Read(Prefab prefab){var size=prefab.size;return LodMass.Read(size.x,size.y,size.z,(x,y,z,side)=>Tone(prefab.GetBlock(x,y,z),prefab.GetTexture(x,y,z)[0],side),(x,y,z)=>Form(prefab.GetBlock(x,y,z)));}
  private static readonly System.Collections.Generic.Dictionary<int,int> forms=new System.Collections.Generic.Dictionary<int,int>();
  /// <summary>Upper side of a block as LodMass.Form, from the mesh the game draws it with. Slabs, ramps, stairs and roofs keep their slope; poles and rails carry no roof.</summary>
  public static int Form(BlockValue value)
  {
   var shape=value.Block.shape as BlockShapeNew;if(shape==null||shape.visualMeshes==null)return LodMass.Cube;int key=value.type<<5|value.rotation&31,form;lock(forms)if(forms.TryGetValue(key,out form))return form;
   // Heights on a small grid inside of the cell, seen from above.
   const int n=8;var top=new float[n*n];for(int i=0;i<top.Length;i++)top[i]=-1;bool any=false;var turn=BlockShapeNew.rotationsToQuats[value.rotation&31];var centre=BlockShapeNew.centerOffsetV;var back=shape.GetRotationOffset(value)-centre;
   for(int m=0;m<Math.Min(7,shape.visualMeshes.Length);m++)
   {
    var mesh=shape.visualMeshes[m];if(mesh==null)continue;var p=new UnityEngine.Vector3[mesh.Vertices.Count];for(int i=0;i<p.Length;i++)p[i]=turn*(mesh.Vertices[i]+centre)+back;
    for(int t=0;t+2<mesh.Indices.Count;t+=3)
    {
     var a=p[mesh.Indices[t]];var b=p[mesh.Indices[t+1]];var c=p[mesh.Indices[t+2]];float area=(b.x-a.x)*(c.z-a.z)-(c.x-a.x)*(b.z-a.z);if(Math.Abs(area)<1e-5f)continue;any=true;
     for(int j=0;j<n;j++)for(int i=0;i<n;i++){float x=(i+.5f)/n,z=(j+.5f)/n,v=((b.x-x)*(c.z-z)-(c.x-x)*(b.z-z))/area,w=((c.x-x)*(a.z-z)-(a.x-x)*(c.z-z))/area,u=1-v-w;if(v<-.001f||w<-.001f||u<-.001f)continue;top[j*n+i]=Math.Max(top[j*n+i],v*a.y+w*b.y+u*c.y);}
    }
   }
   if(!any)form=LodMass.Cube;
   else
   {
    int covered=0;float sum=0;foreach(float h in top)if(h>=0){covered++;sum+=h;}
    if(covered*5<n*n*2)form=LodMass.Pole;
    else
    {
     // The slope continues to the edge: the outermost sample plus half of the step before it.
     var corner=new int[4];for(int k=0;k<4;k++){int x=(k&1)==0?0:n-1,z=k<2?0:n-1,dx=x==0?1:-1,dz=z==0?1:-1;float h=top[z*n+x],hx=top[z*n+x+dx],hz=top[(z+dz)*n+x];if(h<0)h=sum/covered;else{if(hx>=0&&Math.Abs(h-hx)<.3f)h+=(h-hx)*.5f;if(hz>=0&&Math.Abs(h-hz)<.3f)h+=(h-hz)*.5f;}corner[k]=Math.Max(0,Math.Min(LodMass.Unit,(int)Math.Round(h*LodMass.Unit)));}
     form=LodMass.Form(corner[0],corner[1],corner[2],corner[3]);
    }
   }
   lock(forms)forms[key]=form;return form;
  }
 }
}

// Development only, see ProbeRunner.cs. Lists what the installed game offers for visible seasons: materials, shaders and properties of its plants.
// The server has no graphics device. Names and properties are real; nothing here shows how anything looks.
using System;using System.Collections;using System.Collections.Generic;using System.IO;using System.Linq;using System.Text;using UnityEngine;
public sealed partial class NativeServerProbe
{
 private IEnumerator Foliage()
 {
  var seen=new Dictionary<Material,HashSet<string>>();int blocks=0,models=0;foreach(var b in Block.list)
  {
   if(b==null||!(b is BlockPlant))continue;blocks++;var shape=b.shape as BlockShapeModelEntity;if(shape==null)continue;Transform prefab=null;try{prefab=shape.getPrefab();}catch(Exception){}if(prefab==null)continue;models++;
   foreach(var r in prefab.GetComponentsInChildren<Renderer>(true))foreach(var m in r.sharedMaterials){if(m==null)continue;HashSet<string> users;if(!seen.TryGetValue(m,out users))seen.Add(m,users=new HashSet<string>());users.Add(b.GetBlockName()+(r is BillboardRenderer?"(billboard)":r.sharedMaterials.Length>1?"(shared)":""));}if(models%10==0)yield return .001;
  }
  var text=new StringBuilder();var shaders=new Dictionary<string,string>();foreach(var e in seen.OrderBy(e=>e.Key.shader.name).ThenBy(e=>e.Key.name))
  {
   var m=e.Key;var s=m.shader;if(!shaders.ContainsKey(s.name))shaders[s.name]=string.Join(" ",Enumerable.Range(0,s.GetPropertyCount()).Select(i=>s.GetPropertyName(i)+":"+s.GetPropertyType(i)).ToArray());
   text.Append(s.name).Append(" | ").Append(m.name).Append(" | color=").Append(m.HasProperty("_Color")?m.GetColor("_Color").ToString():"-").Append(" cutoff=").Append(m.HasProperty("_Cutoff")?m.GetFloat("_Cutoff").ToString("F2"):"-").Append(" tex=").Append(m.HasProperty("_MainTex")&&m.GetTexture("_MainTex")!=null?m.GetTexture("_MainTex").name:"-").Append(" keys=").Append(string.Join(",",m.shaderKeywords)).Append(" | ").Append(e.Value.Count).Append(": ").AppendLine(string.Join(",",e.Value.Take(5).ToArray()));
  }
  for(int i=0;i<MeshDescription.meshes.Length;i++){var d=MeshDescription.meshes[i];if(d==null)continue;var all=new List<Material>{d.material};if(d.materialDistant!=null)all.Add(d.materialDistant);foreach(var m in all){if(m==null){text.Append("MESH ").Append(i).Append(' ').Append(d.Name).AppendLine(" no material");continue;}text.Append("MESH ").Append(i).Append(' ').Append(d.Name).Append(" | ").Append(m.name).Append(" | ").AppendLine(m.shader.name);if(!shaders.ContainsKey(m.shader.name))shaders[m.shader.name]=string.Join(" ",Enumerable.Range(0,m.shader.GetPropertyCount()).Select(k=>m.shader.GetPropertyName(k)+":"+m.shader.GetPropertyType(k)).ToArray());}}
  foreach(var b in Block.list){if(b==null||!b.GetBlockName().StartsWith("treeOak",StringComparison.Ordinal))continue;var shape=b.shape as BlockShapeModelEntity;var prefab=shape==null?null:shape.getPrefab();if(prefab==null)continue;foreach(var f in prefab.GetComponentsInChildren<MeshFilter>(true)){var q=f.sharedMesh;text.Append("OAK ").Append(b.GetBlockName()).Append(' ').Append(f.name).Append(" readable=").Append(q!=null&&q.isReadable).Append(" vertices=").Append(q==null?0:q.vertexCount).Append(" subs=").Append(q==null?0:q.subMeshCount).Append(" triangles by type=").Append(Types(q)).AppendLine();}}
  foreach(var s in shaders)text.Append("SHADER ").Append(s.Key).Append(" = ").AppendLine(s.Value);File.WriteAllText(Path.Combine(Path.GetDirectoryName(report),"foliage.txt"),text.ToString());data["plantBlocks"]=blocks;data["models"]=models;data["materials"]=seen.Count;data["shaders"]=string.Join(", ",shaders.Keys.ToArray());Require(models>0,"no plant models");
 }
 /// <summary>SpeedTree 8 keeps the kind of every vertex in the fourth number of its third texture coordinate: 0 branch, 1 frond, 2 leaf, 3 leaf that faces the camera.</summary>
 private static string Types(Mesh m)
 {
  if(m==null||!m.isReadable)return "-";var result="";for(int channel=1;channel<4;channel++){var uv=new List<Vector4>();m.GetUVs(channel,uv);if(uv.Count!=m.vertexCount){result+="uv"+channel+" missing ";continue;}var n=new SortedDictionary<int,int>();var t=m.triangles;for(int i=0;i<t.Length;i+=3){int k=(int)(uv[t[i]].w+.25f);int c;n.TryGetValue(k,out c);n[k]=c+1;}result+="uv"+channel+"["+string.Join(" ",n.Take(6).Select(e=>e.Key+":"+e.Value).ToArray())+"] ";}return result;
 }
}

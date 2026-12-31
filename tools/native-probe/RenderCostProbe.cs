// Development only, see ProbeRunner.cs. What the main thread of a client pays for the distant view, measured with the real engine on a null device.
using System;using System.Collections;using System.Collections.Generic;using System.Diagnostics;using System.Globalization;using System.IO;using System.Linq;using System.Reflection;using System.Threading;using System.Threading.Tasks;using InfiniteWorld.Core;using InfiniteWorld.Generation;using InfiniteWorld.Terrain.Experiment;using UnityEngine;
public sealed partial class NativeServerProbe
{
 private static Mesh Flat(Vector3[] p,Vector2[] uv,int[] t){var m=new Mesh();m.vertices=p;m.uv=uv;m.triangles=t;return m;}
 // Right triangles with legs a x b in the world and u x v in the texture.
 private static Mesh Loose(params float[][] rows){var p=new List<Vector3>();var uv=new List<Vector2>();foreach(var r in rows){p.Add(Vector3.zero);p.Add(new Vector3(r[0],0,0));p.Add(new Vector3(0,r[1],0));uv.Add(Vector2.zero);uv.Add(new Vector2(r[2],0));uv.Add(new Vector2(0,r[3]));}return Flat(p.ToArray(),uv.ToArray(),Enumerable.Range(0,p.Count).ToArray());}
 /// <summary>What single calls of one picture cost.</summary>
 private IEnumerator DrawCosts()
 {
  // Main thread calls of one picture.
  var mesh=Loose(new[]{1f,1,1,1});var material=new Material(Shader.Find("Standard")??Shader.Find("Hidden/InternalErrorShader"));var block=new MaterialPropertyBlock();var tex=new Texture2D(2,2);foreach(string n in new[]{"a","b","c","d"})block.SetTexture("_"+n,tex);block.SetVector("_v",Vector4.one);var go=new GameObject("probe camera");var cam=go.AddComponent<Camera>();cam.enabled=false;var planes=GeometryUtility.CalculateFrustumPlanes(cam);var box=new Bounds(new Vector3(0,0,50),Vector3.one*16);var cost=new List<string>();const int N=2000;
  Action<string,Action> time=(n,body)=>{for(int w=0;w<200;w++)body();long t=Stopwatch.GetTimestamp();for(int i=0;i<N;i++)body();cost.Add(n+" "+(Samples.Since(t)*1000/N).ToString("F3",CultureInfo.InvariantCulture)+" us");};
  time("TestPlanesAABB",()=>GeometryUtility.TestPlanesAABB(planes,box));yield return null;time("DrawMesh",()=>Graphics.DrawMesh(mesh,Matrix4x4.identity,material,0,cam,0,null,UnityEngine.Rendering.ShadowCastingMode.On,true));yield return null;time("DrawMesh with property block",()=>Graphics.DrawMesh(mesh,Matrix4x4.identity,material,0,cam,0,block,UnityEngine.Rendering.ShadowCastingMode.On,true));yield return null;
  var rp=new RenderParams(material){camera=cam,matProps=block,receiveShadows=true,shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.On};time("RenderMesh with property block",()=>Graphics.RenderMesh(ref rp,mesh,0,Matrix4x4.identity));yield return null;if(SystemInfo.supportsInstancing){var many=Enumerable.Repeat(Matrix4x4.identity,1000).ToArray();material.enableInstancing=true;time("DrawMeshInstanced 1000",()=>Graphics.DrawMeshInstanced(mesh,0,material,many,1000,null,UnityEngine.Rendering.ShadowCastingMode.On,true,0,cam));yield return null;time("DrawMeshInstanced 10",()=>Graphics.DrawMeshInstanced(mesh,0,material,many,10,null,UnityEngine.Rendering.ShadowCastingMode.On,true,0,cam));}
  data["calls"]=string.Join("; ",cost.ToArray());UnityEngine.Object.Destroy(go);yield return null;
 }
 /// <summary>Loads the client renderer that tools/native_server.py built for this test, and drives it (client/ClientHarness.cs).</summary>
 private IEnumerator Client(string what)
 {
  string folder=Path.Combine(root,"client-under-test");Assembly.LoadFrom(Path.Combine(folder,"ClientUnderTest.dll"));var run=Assembly.LoadFrom(Path.Combine(folder,"ClientHarness.dll")).GetType("ClientHarness",true).GetMethod("Run");
  var current=InfiniteNativeWorldAdapter.Current;var definition=typeof(InfiniteNativeWorldAdapter).GetField("definition",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(current);return (IEnumerator)run.Invoke(null,new object[]{what,data,Source,definition,root,typeof(InfiniteNativeWorldAdapter).Assembly.GetType("InfiniteWorld.Terrain.Experiment.NativePrefabs",true)});
 }
}

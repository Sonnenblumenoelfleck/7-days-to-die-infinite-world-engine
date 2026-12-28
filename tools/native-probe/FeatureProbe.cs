// Development only, see ProbeRunner.cs.
using System;using System.Collections;using System.Collections.Generic;using System.Linq;using System.Threading;using InfiniteWorld.Terrain.Experiment;
public sealed partial class NativeServerProbe
{
 // Copies that no chunk uses, so the test cannot harm the running world. The fields are read only for normal code.
 private static void Table(TileEntityCompositeData d,Dictionary<Type,int> table){typeof(TileEntityCompositeData).GetField("featureIndexByType").SetValue(d,table);}
 private static TileEntityCompositeData Copy(TileEntityCompositeData from){var d=(TileEntityCompositeData)System.Runtime.Serialization.FormatterServices.GetUninitializedObject(typeof(TileEntityCompositeData));typeof(TileEntityCompositeData).GetField("Features").SetValue(d,from.Features);Table(d,new Dictionary<Type,int>());return d;}
 /// <summary>Asks one shared feature table on several threads at once, the way parallel chunk reads do: first empty as the game leaves it, then as IWE prepares it.</summary>
 private IEnumerator Features()
 {
  var blocks=TileEntityCompositeData.FeaturesByBlock.Values.ToArray();var asked=NativeFeatures.Asked().ToArray();data["blocks"]=blocks.Length;data["types"]=asked.Length;
  var ask=typeof(TileEntityCompositeData).GetMethods().Single(m=>m.Name=="GetFeatureIndex"&&m.IsGenericMethodDefinition);
  foreach(var b in blocks)
  {
   Require(asked.All(b.featureIndexByType.ContainsKey),"a feature table is not complete");var fresh=Copy(b);
   foreach(var t in asked)Require((int)ask.MakeGenericMethod(t).Invoke(fresh,null)==b.featureIndexByType[t],"the prepared table differs from the game for "+t.Name);
  }
  yield return .001;var most=blocks.OrderByDescending(b=>b.Features.Count).First();var copy=Copy(most);
  var questions=asked.Select(t=>(Func<int>)Delegate.CreateDelegate(typeof(Func<int>),copy,ask.MakeGenericMethod(t))).ToArray();var right=asked.Select(t=>most.featureIndexByType[t]).ToArray();foreach(var q in questions)q();
  foreach(bool ready in new[]{false,true})
  {
   int errors=0,wrong=0;const int threads=4,rounds=20000;
   var task=System.Threading.Tasks.Task.Run(()=>{using(var gate=new Barrier(threads,x=>Table(copy,ready?new Dictionary<Type,int>(most.featureIndexByType):new Dictionary<Type,int>())))
   {
    var all=Enumerable.Range(0,threads).Select(n=>new Thread(()=>{for(int r=0;r<rounds;r++){gate.SignalAndWait();for(int i=0;i<questions.Length;i++){int k=(i+n*5)%questions.Length;try{if(questions[k]()!=right[k])Interlocked.Increment(ref wrong);}catch(Exception){Interlocked.Increment(ref errors);}}}}){IsBackground=true}).ToArray();foreach(var t in all)t.Start();foreach(var t in all)t.Join();
   }});
   var end=DateTime.UtcNow.AddSeconds(60);while(!task.IsCompleted&&DateTime.UtcNow<end)yield return .05;if(task.IsFaulted)throw task.Exception.InnerException;
   data[ready?"preparedErrors":"emptyErrors"]=task.IsCompleted?errors:-1;data[ready?"preparedWrong":"emptyWrong"]=wrong;if(ready)Require(task.IsCompleted&&errors==0&&wrong==0,"the prepared table fails on several threads");
  }
 }
}

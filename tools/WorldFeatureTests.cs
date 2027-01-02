// Can this build read a saved world? List of stored data and names of blocks, without the game.
using System;using System.Collections.Generic;using System.IO;using System.Linq;using System.Text;using InfiniteWorld.Core;
static class WorldFeatureTests
{
 static int checks,failures;static void Check(bool ok,string what){checks++;if(!ok){failures++;Console.WriteLine("FAIL "+what);}}
 static byte[] Names(params string[] names){var m=new MemoryStream();var w=new BinaryWriter(m,Encoding.UTF8);w.Write(1);w.Write(names.Length);int id=100;foreach(string n in names){w.Write(id++);w.Write(n);}return m.ToArray();}
 static bool Damaged(byte[] b){try{WorldFeatures.Names(b);return false;}catch(InvalidDataException){return true;}}
 static int Main()
 {
  string dir=Path.Combine(Path.GetTempPath(),"iwe-features-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(dir);string list=Path.Combine(dir,WorldFeatures.FileName);
  try
  {
   Check(WorldFeatures.Problem(dir)==null&&!WorldFeatures.Note(dir)&&!File.Exists(list),"new world");Check(WorldFeatures.Problem(Path.Combine(dir,"absent"))==null,"no folder");
   File.WriteAllText(Path.Combine(dir,"seasons.txt"),"x");Check(WorldFeatures.Note(dir)&&!WorldFeatures.Note(dir),"written once");Check(WorldFeatures.Problem(dir)==null,"same build");
   File.WriteAllText(Path.Combine(dir,"bloodmoon.txt"),"x");Check(WorldFeatures.Note(dir),"more data");string text=File.ReadAllText(list);Check(text.Contains("bloodmoon=1\n")&&text.Contains("seasons=1\n"),"content "+text);
   // An older build: without the kind, or with a lower version.
   string p=WorldFeatures.Problem(dir,"IWE-DATA;seasons=1;");Check(p!=null&&p.Contains("bloodmoon 1 (unknown to this build)")&&!p.Contains("seasons"),"unknown kind: "+p);File.WriteAllText(list,StateText.Write("IWE-FEATURES-1",new[]{new KeyValuePair<string,string>("plants","99")}));p=WorldFeatures.Problem(dir);Check(p!=null&&p.Contains("plants 99 (this build reads "),"newer version: "+p);
   string kept=File.ReadAllText(list);WorldFeatures.Problem(dir);Check(File.ReadAllText(list)==kept,"asking changes nothing");File.WriteAllText(list,kept.Replace("99","98"));Check((WorldFeatures.Problem(dir)??"").Contains("damaged"),"damaged list");
  }
  finally{Directory.Delete(dir,true);}
  var known=WorldFeatures.Known();Check(known.Count>=6&&known.Values.All(v=>v>0),"formats");
  string[] names={"air","terrStone","IWE_growLight","Straßenö","IWE_fuelStill",new string('x',200)};var data=Names(names);Check(WorldFeatures.Names(data).SequenceEqual(names),"names of the game");for(int i=0;i<data.Length;i++)Check(Damaged(data.Take(i).ToArray()),"cut at "+i);Check(Damaged(data.Concat(new byte[]{1}).ToArray()),"too long");Check(Damaged(new byte[]{2,0,0,0,0,0,0,0})&&Damaged(new byte[]{1,0,0,0,255,255,255,255}),"other version and count");
  Check(WorldFeatures.Missing("blocks",names,n=>true)==null&&WorldFeatures.Missing("blocks",new[]{"oldModBlock"},n=>false)==null,"only IWE names count");var m=WorldFeatures.Missing("blocks",names,n=>n!="IWE_growLight");Check(m!=null&&m.Contains("1 IWE blocks")&&m.Contains("IWE_growLight")&&!m.Contains("fuelStill"),"missing "+m);Check(WorldFeatures.Missing("blocks",Enumerable.Range(0,20).Select(i=>"IWE_"+i),n=>false).Contains("20 IWE blocks"),"many");
  Check(WorldFeatures.Declared("<configs><append><block name=\"IWE_a\"/><block  id=\"4\" name=\"IWE_b\">\n<property name=\"IWE_Climate\" value=\"x\"/></block><item name=\"IWE_c\"/><block name=\"other\"/>").SequenceEqual(new[]{"IWE_a","IWE_b","IWE_c"}),"declared names");
  Console.WriteLine((failures==0?"PASS":"FAIL")+" world features "+checks+" checks, "+failures+" failures");return failures==0?0:1;
 }
}

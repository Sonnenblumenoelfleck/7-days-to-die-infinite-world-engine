// TEST FIXTURE. Not the game and not a stand-in for it: invented classes that change in the ways a game update can.
// Compiled to an assembly with the game's name because the check looks for that name. Never packaged.
using System;using System.Collections.Generic;
#if REBUILT
// Shifts every token and changes the file hash.
public class AddedClass{public string Text="only here";public int Method(){return 1;}}
#endif
public static class Constants
{
#if REBUILT
 public const string cAdded="x";
#endif
#if MAJOR4
 public const int cVersionMajor=4,cVersionMinor=0,cVersionBuild=1;
#elif BUILD11
 public const int cVersionMajor=3,cVersionMinor=40,cVersionBuild=11;
#else
 public const int cVersionMajor=3,cVersionMinor=40,cVersionBuild=10;
#endif
}
public enum FixturePreference
{
#if ENUM_SHIFTED
 Inserted,
#endif
 World,Name,Players
#if ENUM_APPENDED
 ,Appended
#endif
}
public class FixtureChunk
{
#if SAVE_FORMAT
 public const uint CurrentSaveVersion=48;
#else
 public const uint CurrentSaveVersion=47;
#endif
#if FIELD_PRIVATE
 internal int X;public int Z;public void SetX(int v){X=v;}
#elif FIELD_TYPE
 public long X;public int Z;public void SetX(int v){X=v;}
#else
 public int X,Z;public void SetX(int v){X=v;}
#endif
 public class Layer{public Dictionary<int,FixtureChunk>[] Rows;public float[,] Heights=new float[2,2];}
}
public class FixtureTerrain
{
 private int seed=7;
#if REBUILT
 public void Unrelated(){Console.WriteLine("new and not used by the mod");}
#endif
#if METHOD_REMOVED
#elif METHOD_PARAMETERS
 public float Height(int x,int z,int y){return Raw(x,z)*2;}
#elif METHOD_RETURN
 public double Height(int x,int z){return Raw(x,z)*2;}
#elif METHOD_STATIC
 public static float Height(int x,int z){return x*2;}
#elif BODY_CHANGED
 // Same name and signature, but one more effect and another control flow.
 public float Height(int x,int z){if(x<0)seed++;return Raw(x,z)*2;}
#else
 public float Height(int x,int z){return Raw(x,z)*2;}
#endif
#if CALLEE_CHANGED
 public float Raw(int x,int z){return x+z+seed+1;}
#else
 public float Raw(int x,int z){return x+z+seed;}
#endif
 public int Decorate(FixtureChunk chunk,List<int> values,ref int total){int sum=0;foreach(int v in values)sum+=v;Func<int,int> add=v=>v+sum;try{total=add(chunk.Z);}catch(OverflowException){total=0;}finally{sum=0;}switch(total){case 0:return 1;case 1:return 2;case 2:return 3;default:return total;}}
 public float Fill(FixtureChunk.Layer layer,float[,] target,Dictionary<string,FixtureChunk.Layer>[] rows){return target[0,0];}
}
public class FixtureStore
{
#if PERSISTENCE_CHANGED
 public byte[] Save(FixtureChunk c,bool compressed){return new byte[4];}
#else
 public byte[] Save(FixtureChunk c){return new byte[4];}
#endif
 public static string Get(FixturePreference p){return p.ToString();}
}
public abstract class FixturePackage
{
#if ABSTRACT_ADDED
 public abstract int Length();
#endif
#if VIRTUAL_REMOVED
 public void Process(){}
#else
 public virtual void Process(){}
#endif
}
public interface IFixtureMod
{
 int Init();
#if INTERFACE_ADDED
 void Stop();
#endif
}
#if !UI_REMOVED
public class FixtureMap{public void Open(){}}
#endif

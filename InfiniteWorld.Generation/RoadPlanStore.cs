using System;using System.IO;using System.Linq;using System.Security.Cryptography;
namespace InfiniteWorld.Generation
{
 // Optional derived planning cache. World/profile checks remain authoritative;
 // corrupt, stale or unreadable entries always fall back to deterministic planning.
 internal sealed class RoadPlanStore
 {
  private readonly string directory,identity;
  internal RoadPlanStore(string directory,string identity){this.directory=directory;this.identity=identity??throw new ArgumentNullException("identity");}
  private static byte[] Hash(byte[] bytes){using(var sha=SHA256.Create())return sha.ComputeHash(bytes);}
  private string FileName(string id){return Path.Combine(directory,BitConverter.ToString(Hash(System.Text.Encoding.UTF8.GetBytes(identity+"/"+id))).Replace("-","").ToLowerInvariant()+".road");}
  internal RegionalRoadPlan Read(string id)
  {
   try{string file=FileName(id);if(!File.Exists(file)||new FileInfo(file).Length>1024*1024)return null;byte[] bytes=File.ReadAllBytes(file);if(bytes.Length<32)return null;byte[] payload=new byte[bytes.Length-32];Buffer.BlockCopy(bytes,32,payload,0,payload.Length);if(!Hash(payload).SequenceEqual(bytes.Take(32)))return null;
    using(var reader=new BinaryReader(new MemoryStream(payload))){if(reader.ReadString()!="IWE-ROAD-PLAN-1"||reader.ReadString()!=identity||reader.ReadString()!=id)return null;string rejection=reader.ReadString();double grade=reader.ReadDouble(),earth=reader.ReadDouble(),fill=reader.ReadDouble(),cut=reader.ReadDouble();int count=reader.ReadInt32();if(count<0||count>16384)return null;var x=new long[count];var z=new long[count];var y=new double[count];var bridge=new bool[count];for(int i=0;i<count;i++){x[i]=reader.ReadInt64();z[i]=reader.ReadInt64();y[i]=reader.ReadDouble();bridge[i]=reader.ReadBoolean();if(double.IsNaN(y[i])||double.IsInfinity(y[i])||y[i]<0||y[i]>255)return null;}if(reader.BaseStream.Position!=reader.BaseStream.Length)return null;return new RegionalRoadPlan(id,x,z,y,grade,earth,rejection.Length==0?null:rejection,0,0,fill,cut,bridge);}
   }catch(IOException){return null;}catch(UnauthorizedAccessException){return null;}catch(ArgumentException){return null;}catch(InvalidDataException){return null;}catch(FormatException){return null;}
  }
  internal void Write(RegionalRoadPlan plan)
  {
   string temp=null;try{Directory.CreateDirectory(directory);if(!File.Exists(FileName(plan.Id))){var files=new DirectoryInfo(directory).GetFiles("*.road");if(files.Length>=512)foreach(var old in files.OrderBy(f=>f.LastWriteTimeUtc).Take(files.Length-511))old.Delete();}
    byte[] payload;using(var stream=new MemoryStream()){using(var writer=new BinaryWriter(stream,System.Text.Encoding.UTF8,true)){writer.Write("IWE-ROAD-PLAN-1");writer.Write(identity);writer.Write(plan.Id);writer.Write(plan.Rejection??"");writer.Write(plan.MaximumGrade);writer.Write(plan.MaximumEarthwork);writer.Write(plan.MaximumFill);writer.Write(plan.MaximumCut);writer.Write(plan.X.Length);for(int i=0;i<plan.X.Length;i++){writer.Write(plan.X[i]);writer.Write(plan.Z[i]);writer.Write(plan.Y[i]);writer.Write(plan.BridgeDeck!=null&&plan.BridgeDeck[i]);}}payload=stream.ToArray();}
    string path=FileName(plan.Id);temp=path+".tmp-"+Guid.NewGuid().ToString("N");using(var stream=File.Create(temp)){var hash=Hash(payload);stream.Write(hash,0,hash.Length);stream.Write(payload,0,payload.Length);}if(File.Exists(path))File.Replace(temp,path,null);else File.Move(temp,path);temp=null;
   }catch(IOException){}catch(UnauthorizedAccessException){}finally{if(temp!=null)try{File.Delete(temp);}catch(IOException){}catch(UnauthorizedAccessException){}}
  }
 }
}
